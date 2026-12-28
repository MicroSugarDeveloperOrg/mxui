using Android.Views;
using Android.Widget;
using MicroSugar.Mxui.Media;
using IButtonHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IButton, MicroSugar.Mxui.PlatformView<Android.Widget.Button>>;

namespace MicroSugar.Mxui.Android;

public class ButtonHandler : ViewHandler<IButton, PlatformView<Button>>, IButtonHander, IBackgroundSetter, IForegroundSetter, IIntrinsicSizeReporter, INativeThemeScope
{
    public ButtonHandler()
        : base(ButtonMapper, ButtonCommandMapper)
    {
    }

    // 被我们覆盖<b>之前</b>的原生背景。主题给的是带按压涟漪的 StateListDrawable，
    // "不干预"时必须把它原样还回去 —— 那是主题资源，靠"置 null"或自己重建都等价不了。
    // 抓取必须发生在第一次覆盖之前，所以用独立标志而不是判 null
    //（原生背景本身可能确实是 null，那也是一种要还回去的状态）。
    global::Android.Graphics.Drawables.Drawable? _originalBackground;
    bool _capturedOriginal;
    IDisposable? _nativeTheme;
    void INativeThemeScope.SetThemeScope(ThemeVariant? variant)
        => (_nativeTheme as INativeThemeScope)?.SetThemeScope(variant);

    global::Android.Content.Res.ColorStateList? _originalBackgroundTint;

    // 最近一次写下去的纯色，用来判"值没变就别重写"。
    bool _hasBackground;
    global::Android.Graphics.Color _appliedColor;

    // 被我们覆盖之前的原生文字色<b>状态列表</b>。与背景同一个道理：
    // 主题给的是一份带多状态的 ColorStateList，覆盖后要能原样还回去。
    // 同理用独立标志（原生值可能就是 null）。
    global::Android.Content.Res.ColorStateList? _originalTextColors;

    // TextColors 万一为 null 时的退路（见 SetForeground 的"撤下"分支）。
    int _originalTextColor;

    bool _capturedTextColors;

    bool _hasForeground;
    Color _appliedForegroundColor;

    // 被我们覆盖之前的原生字体（<c>Typeface</c> 与文字尺寸）。与背景 / 前景同一个道理：
    // 按钮的默认字体来自主题（Android 的默认按钮是有自己字号的），
    // "不干预"必须<b>原样还回去</b>，不能用某个常量当默认值 —— 那会把主题观感改掉。
    // 抓取发生在第一次覆盖之前，所以用独立标志（原生 Typeface 可能本来就是 null）。
    global::Android.Graphics.Typeface? _originalTypeface;
    float _originalTextSize;
    bool _capturedFont;
    bool _hasFont;

    public static IPropertyMapper<IButton, IButtonHander> ButtonMapper = new PropertyMapper<IButton, IButtonHander>(ViewHandler.ViewMapper)
    {
        [nameof(IButton.Content)] = MapContent,
        [nameof(IButton.IsEnabled)] = MapIsEnabled,
        [nameof(IButton.Width)] = MapWidth,
        [nameof(IButton.Height)] = MapHeight,
        // 前景键在本桥自己的 ButtonMapper 上（不在全局 ViewMapper 里），
        // 映射体共用 Core 的 ForegroundMapping.Map。理由见 IForegroundSetter。
        [nameof(IButton.Foreground)] = ForegroundMapping.Map,

        // 字体同理注册在本桥自己的 ButtonMapper 上，落地见 MapTextStyle。
        [nameof(IButton.TextStyle)] = MapTextStyle,
    };

    // 上游换成平台级 mapper，这样 Button 也支持 SetFrame（布局结果落地）。
    public static ICommandMapper<IButton, IButtonHander> ButtonCommandMapper = new CommandMapper<IButton, IButtonHander>(MxuiPlatformCommands.Default)
    {
    };

    protected override PlatformView<Button> CreatePlatformElement()
    {
        var context = AndroidContext.CurrentActivity
            ?? throw new InvalidOperationException(
                "AndroidContext.CurrentActivity is null. " +
                "Ensure MainActivity.OnCreate sets it before constructing views.");

        var button = new Button(context);
        return new PlatformView<Button>(button, nint.Zero, button.Dispose);
    }

    protected override void ConnectHandler(IButton virtualView, PlatformView<Button> platformView)
    {
        // 点击上报：原生事件 → VirtualView.OnClick()（平台 → 虚拟的既定上报模式）。
        if (platformView.View is { } button)
        {
            button.Click += Button_Click;
            _nativeTheme = AndroidNativeAppearance.BindText(button, defaults => {
                _originalBackground = defaults.Background; _originalBackgroundTint = defaults.BackgroundTint; _capturedOriginal = true;
                _originalTextColors = defaults.Text; _originalTextColor = defaults.TextColor; _capturedTextColors = true;
                if (!_hasBackground) AndroidNativeAppearance.ApplyBackground(button, defaults.Background, defaults.BackgroundTint);
                if (!_hasForeground) button.SetTextColor(defaults.Text);
            });
        }
    }

    protected override void DisconnectHandler(IButton virtualView, PlatformView<Button> platformView)
    {
        _nativeTheme?.Dispose(); _nativeTheme = null; _originalBackgroundTint = null;
        if (platformView.View is { } button) button.Click -= Button_Click;

        // handler 会被复用而平台视图会被 Dispose 重建，所以记账全部归零
        // —— 否则下一个视图会带着"我已经抓过原生背景了"的错误前提开工。
        _originalBackground = null;
        _capturedOriginal = false;
        _hasBackground = false;
        _appliedColor = default;

        _originalTextColors = null;
        _originalTextColor = default;
        _capturedTextColors = false;
        _hasForeground = false;
        _appliedForegroundColor = default;

        _originalTypeface = null;
        _originalTextSize = default;
        _capturedFont = false;
        _hasFont = false;
    }

    /// <summary>
    /// <see cref="IButton.TextStyle"/> 的 Android 落地：<c>Typeface</c> + <c>SetTextSize</c>。
    ///
    /// <para>
    /// <b>与 <c>TextBlockHandler</c> 同一套语义，但按钮侧必须"抓原值再还原"</b>：
    /// Android 的默认按钮字体与字号来自<b>主题</b>（并不是某个系统常量），
    /// 所以"不干预"的正确实现是<b>把第一次覆盖之前的值原样还回去</b>，
    /// 而不是写一个猜出来的"默认字号"。抓取发生在第一次覆盖之前 ⇒ 用独立标志判"抓过没有"。
    /// </para>
    ///
    /// <para>
    /// ★ <b>字号用 px</b>：<see cref="Typography.FontDescriptor.FontSize"/> 是逻辑像素，
    /// 过 <c>Dpi.ToPx</c> 换成设备像素再交给 <c>SetTextSize</c>（与 <c>MapWidth</c> 同一条换算）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 改字体会改变按钮的内容尺寸（<c>IIntrinsicSizeReporter</c> 量的是<b>这个活跃按钮</b>），
    /// 但重新测量的时机由 Core 负责（<c>Button</c> 把失效排在 Handler 下发之后）。
    /// </para>
    /// </summary>
    static void MapTextStyle(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;

        var handler = (ButtonHandler)viewHandler;
        if (!handler._capturedFont)
        {
            handler._originalTypeface = button.Typeface;
            handler._originalTextSize = button.TextSize;
            handler._capturedFont = true;
        }

        var style = virtualView.TextStyle;
        if (Typography.FontFamilyResolver.UsesNativeDefault(style))
        {
            // 默认描述符（= 不干预）：把主题给的那份原样还回去。
            if (!handler._hasFont) return;
            handler._hasFont = false;
            if (handler._originalTypeface is not null) button.Typeface = handler._originalTypeface;
            button.SetTextSize(global::Android.Util.ComplexUnitType.Px, handler._originalTextSize);
            return;
        }

        button.Typeface = AndroidFonts.Create(style);
        button.SetTextSize(global::Android.Util.ComplexUnitType.Px, Dpi.ToPx(style.FontSize, button));
        handler._hasFont = true;
    }

    /// <summary>
    /// <see cref="IView.Background"/> 的 Android 落地。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— 换成 <c>ColorDrawable</c>。</item>
    /// <item>渐变 / 贴图 / 其它形态 —— <b>降级为不干预</b>（还回覆盖前的原生背景）。
    /// 渐变在本平台其实有现成的 <see cref="BrushDrawable"/>（容器侧就在用它），
    /// 这里不用它是因为 <c>Button</c> 的背景只有<b>一个</b>槽位、而且我们还要能区分
    /// "按钮自己的填充"与将来可能出现的描边 —— 与容器共用一个槽位会互相覆盖。
    /// 真要扩到渐变时，落点就是这里：换掉 <c>ColorDrawable</c> 那一句即可。</item>
    /// <item><c>null</c>（不干预）—— 交还覆盖前的原生背景。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么"不干预"要还回原生背景而不是置 <c>null</c></b>：
    /// Android 的 <c>Button</c> 默认背景是主题给的 <c>StateListDrawable</c>，
    /// 它同时承载了按钮的<b>形状与按压涟漪</b>。文档里"没有背景"与"透明背景"是两回事
    /// （前者让下层透出来，后者是画一层透明上去），而这里两种都不是我们要的 ——
    /// 我们要的是"框架没干预过"的原始外观。所以只能把覆盖前那一份原样放回去，
    /// 这也是唯一能让涟漪回来的做法。
    /// </para>
    ///
    /// <para>
    /// <b>代价（写在这里以免日后当成 bug）</b>：一旦设了纯色，
    /// 按钮就换成 <c>ColorDrawable</c>，<b>主题原生的按压涟漪随之消失</b>
    /// （颜色看得见，但按下去没有水面波纹那一下）。要同时保住涟漪得走
    /// <c>BackgroundTintList</c>，但那依赖"主题给的背景 Drawable 恰好支持 tint"，
    /// 不同的 <c>buttonStyle</c> 下结果不一致 —— 宁可要一个"颜色一定看得见、
    /// 涟漪一定没有"的确定行为，也不要一个"有的主题有效、有的主题什么都没发生"的
    /// 不确定行为（后者正是 <c>Background</c> 当初被报成静默失效的形态）。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } button) return;

        // 第一次进来先留底：此刻的 Background 还是主题给的那一份。
        if (!_capturedOriginal)
        {
            _originalBackground = button.Background;
            _originalBackgroundTint = button.BackgroundTintList;
            _capturedOriginal = true;
        }

        if (!brush.TryGetSolid(out var c))
        {
            // null（不干预）/ 渐变 / 贴图 / 认不出的形态：收敛到同一个动作 —— 还回原生背景。
            if (!_hasBackground) return;
            _hasBackground = false;
            AndroidNativeAppearance.ApplyBackground(button, _originalBackground, _originalBackgroundTint);
            return;
        }

        // 注意 Android.Graphics.Color 的构造顺序是 (R, G, B, A)，与我们的 ARGB 相反
        //（与 PanelHandler 的写法一致，别按字段名直觉摆错）。
        var color = new global::Android.Graphics.Color(c.R, c.G, c.B, c.A);

        // 值没变就不重写 —— 换 Drawable 会让按钮重新布局一次。
        if (_hasBackground && _appliedColor == color) return;

        _hasBackground = true;
        _appliedColor = color;
        if (button.BackgroundTintList is not null) button.BackgroundTintList = null;
        button.Background = new global::Android.Graphics.Drawables.ColorDrawable(color);
    }

    /// <summary>
    /// <see cref="IButton.Foreground"/> 的 Android 落地。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：<b>一切 <c>Color</c> 值</b> ——
    /// <c>TextView.SetTextColor</c> 收的就是颜色，没有形态可判、没有降级分支。
    /// </para>
    ///
    /// <para>
    /// <b>为什么"不干预"要还回捕获的原生 <c>TextColors</c> 状态列表</b>（与背景侧同一条道理）：
    /// 主题给的文字色是一份<b>带多状态的 <c>ColorStateList</c></b>（正常 / 禁用 / …… 各有颜色），
    /// 置 <c>null</c> 或自己拼一个颜色都等价不了它。所以进 handler 后第一件事是留底。
    /// 万一主题根本没给状态列表（<c>TextColors</c> 为 <c>null</c>），
    /// 就退一步用当时解析出来的单一色 <c>CurrentTextColor</c> 留底 ——
    /// 保证"撤下前景"在任何情况下都真的撤得掉，而不是卡在我们写过的颜色上。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 代价（写在这里以免日后当成 bug）：<c>SetTextColor</c> 会把状态列表整个换掉，
    /// 于是禁用态不再变灰</b>。理由是 <c>SetTextColor(int)</c> 在框架内部的实现正是
    /// <c>setTextColor(ColorStateList.valueOf(color))</c> —— 一个"所有状态同一个色"的列表，
    /// 原本"禁用时用另一档颜色"的信息就此丢失。要保住状态语义，框架得自己重建一份
    /// 带禁用档的列表，而禁用档该是什么颜色只能猜（各 <c>buttonStyle</c> 不同）——
    /// 宁可要一个"颜色一定看得见、禁用态一定不变灰"的确定行为，
    /// 也不要一个"有的主题正常、有的主题什么都没发生"的不确定行为
    /// （后者正是 <c>Background</c> 当初被报成静默失效的形态）。
    /// <b>所以本平台上"灰着的按钮看起来还是灰的"这条不成立</b> ——
    /// 与 WinForms / WinUI 相反（那两处由平台自己保证禁用观感）。
    /// </para>
    ///
    /// <para>
    /// <b>alpha</b>：<c>Android.Graphics.Color</c> 的构造顺序是 <c>(R, G, B, A)</c>，
    /// 与我们的 ARGB 相反（与背景侧同一处写法，别按字段名直觉摆错）。
    /// 半透明文字色本平台能表达，会与底色混合。
    /// </para>
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } button) return;

        // 第一次进来先留底：此刻的 TextColors / 解析色还是主题给的那一份。
        if (!_capturedTextColors)
        {
            _originalTextColors = button.TextColors;
            _originalTextColor = button.CurrentTextColor;
            _capturedTextColors = true;
        }

        if (color is not { } c)
        {
            // null（不干预）：收敛到一个动作 —— 还回覆盖前的原生文字色。
            if (!_hasForeground) return;
            _hasForeground = false;
            _appliedForegroundColor = default;

            if (_originalTextColors is not null) button.SetTextColor(_originalTextColors);
            else button.SetTextColor(new global::Android.Graphics.Color(_originalTextColor));
            return;
        }

        if (_hasForeground && _appliedForegroundColor == c) return;

        _hasForeground = true;
        _appliedForegroundColor = c;
        button.SetTextColor(new global::Android.Graphics.Color(c.R, c.G, c.B, c.A));
    }

    // 上报平台原始数据（见 ClickEventArgs）。Android 的 Click 只给 sender、
    // 不给坐标，所以 NativeEvent 传按钮自己 —— 这是本平台能提供的最完整的一份。
    void Button_Click(object? sender, System.EventArgs e)
        => (VirtualView as IButton)?.OnClick(ClickEventArgs.FromNativeEvent(sender, e));

    static void MapContent(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        var content = virtualView.Content ?? string.Empty;
        if (button.Text != content) button.Text = content;
    }

    // 读的是<b>合成启用态</b>（用户意图 且 命令可执行），不是 IButton.IsEnabled 那个纯用户意图。
    // 通知键名仍是 IsEnabled —— Core 在合成值变化时用同一个键下发，所以本文件不知道
    // 命令的存在，也不需要知道（理由见 IButton.IsEnabledEffective）。
    static void MapIsEnabled(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        if (button.Enabled != virtualView.IsEnabledEffective) button.Enabled = virtualView.IsEnabledEffective;
    }

    // 注意：Width / Height 的"最终落点"是 SetFrame（见 MxuiPlatformCommands），
    // 那里会把逻辑像素乘上 density 再写进 LayoutParameters。这两个映射只在
    // SetFrame 尚未跑过时提供一个初值（例如控件被创建但还没参与布局），
    // 因此<b>也必须做同样的密度换算</b>，否则两处写入的单位不一致 ——
    // 后写的一方会以错误的比例覆盖前一方，在 Canvas 这类"坐标与尺寸都靠 SetFrame
    // 落地"的容器里表现为子视图尺寸/位置错乱。（换算统一走 Dpi，见那张说明。）
    // ⚠ 改宽高必须新建 LayoutParameters 整体赋值，不能就地改字段（lp.Width = w）再指望
    // 生效 —— 就地改字段不会触发 View.setLayoutParams()，父容器已处于 layout-requested
    // 状态时 RequestLayout 会被短路，表现为"改了 Width 但屏幕上尺寸没变"。
    // 与 MxuiPlatformCommands.ApplyFrame 顶部注释是同一个坑，按运行时具体类型克隆
    // 保留 margin 等字段，只替换 Width/Height。
    static void MapWidth(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;

        int w = Dpi.ToPx(virtualView.Width, button);
        var lp = button.LayoutParameters;
        if (lp is null)
        {
            button.SetMinimumWidth(w);
            return;
        }
        if (lp.Width == w) return;

        button.LayoutParameters = lp switch
        {
            FrameLayout.LayoutParams flp => new FrameLayout.LayoutParams(flp) { Width = w },
            ViewGroup.MarginLayoutParams mlp => new ViewGroup.MarginLayoutParams(mlp) { Width = w },
            _ => new ViewGroup.LayoutParams(w, lp.Height),
        };
    }

    static void MapHeight(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;

        int h = Dpi.ToPx(virtualView.Height, button);
        var lp = button.LayoutParameters;
        if (lp is null)
        {
            button.SetMinimumHeight(h);
            return;
        }
        if (lp.Height == h) return;

        button.LayoutParameters = lp switch
        {
            FrameLayout.LayoutParams flp => new FrameLayout.LayoutParams(flp) { Height = h },
            ViewGroup.MarginLayoutParams mlp => new ViewGroup.MarginLayoutParams(mlp) { Height = h },
            _ => new ViewGroup.LayoutParams(lp.Width, h),
        };
    }


    /// <summary>
    /// <see cref="IIntrinsicSizeReporter"/> 的 Android 落地：<c>View.Measure(spec, spec)</c> +
    /// <c>MeasuredWidth</c> / <c>MeasuredHeight</c>。
    ///
    /// <para>
    /// <b>为什么给 <c>UNSPECIFIED</c></b>：那个模式的语义正是"我要内容想要多大"。
    /// 关键在它<b>不读 <c>LayoutParameters</c> 里的固定宽高</b> —— 而本桥的落帧恰恰是把尺寸写进
    /// <c>LayoutParameters</c>（见 <c>MapWidth</c> / <c>MapHeight</c>）。所以这里不会像 WinForms
    /// 的 <c>PreferredSize</c> 那样把"画"的结果回声成"量"的结果，不构成回路。
    /// </para>
    ///
    /// <para>
    /// <b><c>Measure(0, 0)</c> 就是 <c>UNSPECIFIED</c> 规格</b>：Android 的
    /// <c>MeasureSpec.MakeMeasureSpec(size, mode)</c> 是 <c>size | mode</c>，
    /// 而 <c>MeasureSpecMode.Unspecified</c> 的值为 <b>0</b> —— 于是 <c>(0, Unspecified) == 0</c>。
    /// 这里写成 <c>MakeMeasureSpec</c> 是为了让意图显式，而不是让人去回忆 0 的含义。
    /// </para>
    ///
    /// <para>
    /// <b>未挂上窗口也能量</b>：Android 的 <c>measure()</c> 是纯计算（TextView 自己按文字与字体算），
    /// 不要求 attach —— 与 GTK 的 realize 要求不同。
    /// </para>
    ///
    /// <para>
    /// <b>单位</b>：读回来的是<b>物理像素</b>，Core 的口径是 DIP —— 过 <c>Dpi.ToDp</c>
    /// （与 <c>Dpi.ToPx</c> 反方向）。
    /// </para>
    /// </summary>
    bool IIntrinsicSizeReporter.TryGetIntrinsicSize(out Size size)
    {
        size = Size.Zero;
        if (PlatformView?.View is not { } button) return false;

        try
        {
            var unspecified = global::Android.Views.View.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified);
            button.Measure(unspecified, unspecified);

            int w = button.MeasuredWidth;
            int h = button.MeasuredHeight;
            if (w <= 0 || h <= 0) return false;

            float density = Dpi.Of(button);
            size = new Size(Dpi.ToDp(w, density), Dpi.ToDp(h, density));
            return size.Width > 0 && size.Height > 0;
        }
        catch
        {
            // 量不出来（控件已释放 / 上下文异常）按"答不出"处理：Core 退回缺省 0，不抛。
            return false;
        }
    }
}
