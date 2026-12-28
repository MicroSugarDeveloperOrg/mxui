using MicroSugar.Mxui.Media;
using IButtonHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IButton, MicroSugar.Mxui.PlatformView<UIKit.UIButton>>;

namespace MicroSugar.Mxui.iOS;

public class ButtonHandler : ViewHandler<IButton, PlatformView<UIButton>>, IButtonHander, IBackgroundSetter, IForegroundSetter, IIntrinsicSizeReporter
{
    public ButtonHandler()
        : base(ButtonMapper, ButtonCommandMapper)
    {
    }

    // "值没变就别写原生属性"这条要求由我们自己记账满足 —— 不拿 UIColor 去比，
    // 因为绑定层的 UIColor 相等性语义（颜色空间、动态色）容易踩坑，
    // 而我们手里这个 Media.Color 结构体本来就有值相等（见 Color 的 IEquatable 实现）。
    bool _hasBackground;
    Color _appliedColor;

    // 同上，前景另记一份（两个属性各自独立，合成一个标志会互相牵连）。
    bool _hasForeground;
    Color _appliedForegroundColor;

    // 被我们覆盖之前的标题字体。按钮的默认标题字体<b>不等于</b> <c>UIFont.SystemFontSize</c>
    //（后者是 17pt 的正文系统字号，而系统按钮的标题另有自己的默认），
    // 所以"不干预"必须<b>抓原值再原样还回去</b>，不能拿一个常量当默认 ——
    // 那会把按钮的字号肉眼可见地改大。抓取在第一次覆盖之前 ⇒ 用独立标志。
    UIFont? _originalFont;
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

    public static ICommandMapper<IButton, IButtonHander> ButtonCommandMapper = new CommandMapper<IButton, IButtonHander>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<UIButton> CreatePlatformElement()
    {
        var button = new UIButton(UIButtonType.System);
        return new PlatformView<UIButton>(button, button.Handle.Handle, button.Dispose);
    }

    private EventHandler? _onTouchUpInside;
    protected override void ConnectHandler(IButton virtualView, PlatformView<UIButton> platformView)
    {
        // 点击上报：TouchUpInside（手指在按钮内抬起才算点击，Apple HIG 语义）
        // → VirtualView.OnClick()（平台 → 虚拟的既定上报模式）。
        if (platformView.View is { } button) button.TouchUpInside += _onTouchUpInside = WeakViewNotification.Handler(this,
                static (handler, sender, args) => handler.Button_TouchUpInside(sender, args),
                static (sender, callback) => ((UIButton)sender).TouchUpInside -= callback);
    }

    protected override void DisconnectHandler(IButton virtualView, PlatformView<UIButton> platformView)
    {
        if (platformView.View is { } button) button.TouchUpInside -= _onTouchUpInside;

        // handler 会被复用，记账归零（平台视图本身由基类 Dispose）。
        _hasBackground = false;
        _appliedColor = default;
        _hasForeground = false;
        _appliedForegroundColor = default;
        _originalFont = null;
        _capturedFont = false;
        _hasFont = false;
    }

    /// <summary>
    /// <see cref="IButton.TextStyle"/> 的 iOS 落地。
    ///
    /// <para>
    /// ★ <b>字体设在 <c>TitleLabel</c> 上，不在按钮自身</b> —— <c>UIButton</c> 没有
    /// 直接的 <c>Font</c> 属性，这是本平台与其余七桥的<b>唯一结构差异</b>
    ///（矩阵里记的就是 <c>TitleLabel.Font</c>）。
    /// </para>
    ///
    /// <para>
    /// ★ <b>"不干预"要还原成"原样"而不是某个常量</b>：系统按钮的默认标题字号与
    /// <c>UIFont.SystemFontSize</c>（17pt 正文）<b>不是一回事</b>，写常量会把按钮字号改掉。
    /// 所以第一次写字体之前先把原值抓下来（与 Android 桥同一条处置）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 改字体会改变按钮的内容尺寸（<c>IIntrinsicSizeReporter</c> 量的是这个活跃按钮），
    /// 但重新测量的时机由 Core 负责（<c>Button</c> 把失效排在 Handler 下发之后）。
    /// </para>
    /// </summary>
    static void MapTextStyle(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        if (button.TitleLabel is not { } label) return;

        var handler = (ButtonHandler)viewHandler;
        if (!handler._capturedFont)
        {
            handler._originalFont = label.Font;
            handler._capturedFont = true;
        }

        var style = virtualView.TextStyle;
        if (Typography.FontFamilyResolver.UsesNativeDefault(style))
        {
            if (!handler._hasFont) return;
            handler._hasFont = false;
            if (handler._originalFont is not null) label.Font = handler._originalFont;
            return;
        }

        label.Font = AppleFonts.CreateUIKitFont(style);
        handler._hasFont = true;
    }

    /// <summary>
    /// <see cref="IView.Background"/> 的 UIKit 落地：直接写 <c>UIView.BackgroundColor</c>。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <c>BackgroundColor</c>。</item>
    /// <item>渐变 / 贴图 / 其它形态 —— <b>降级为不干预</b>（撤下底色）。
    /// 容器侧这两形态是挂背景子层实现的（见 <c>PanelHandler</c> 的
    /// <c>CAGradientLayer</c> / <c>ImageLayers</c>）；按钮这里不挂，
    /// 是因为按钮的 layer 上已经有它自己的内容层，再插一个同尺寸背景子层
    /// 需要同时接管"尺寸同步"，而 Button 没有 <c>IMapSetFrame</c> 之外的尺寸回调面
    /// —— 收益（按钮上的渐变）远小于代价。要扩时落点就是这里。</item>
    /// <item><c>null</c>（不干预）—— 撤下底色。<b>是 <c>null</c> 而不是
    /// <c>UIColor.Clear</c></b>："我不管"与"我要透明"是两回事（与 <c>PanelHandler</c>
    /// 的既有约定一致）。本平台建的是 <c>UIButtonType.System</c>，它本来就没有底色，
    /// 所以交还出去的效果正是"系统默认外观"。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>它曾经的那条"已知的观感限制"已经随 <c>Foreground</c> 一起解掉了</b>：
    /// 本桥的标题原本没有独立的颜色属性（<c>UIButtonType.System</c> 用的是系统 tint 色），
    /// 把底色设成深色时标题会看不清。现在 <see cref="IButton.Foreground"/> 已经落地
    /// （见本类的 <c>SetForeground</c>），两者一起用即可 ——
    /// 这一段留下来是因为"当时为什么那样、后来怎么解"同样值得记。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } button) return;

        if (!brush.TryGetSolid(out var c))
        {
            // null（不干预）/ 渐变 / 贴图 / 认不出的形态：收敛到同一个动作 —— 撤下底色。
            if (!_hasBackground) return;
            _hasBackground = false;
            _appliedColor = default;
            button.BackgroundColor = null;
            return;
        }

        if (_hasBackground && _appliedColor == c) return;

        _hasBackground = true;
        _appliedColor = c;
        button.BackgroundColor = UIColor.FromRGBA(c.R, c.G, c.B, c.A);
    }

    /// <summary>
    /// <see cref="IButton.Foreground"/> 的 UIKit 落地：写 <c>UIButton</c> 的标题颜色。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：<b>一切 <c>Color</c> 值</b> ——
    /// <c>SetTitleColor</c> 收的就是颜色，没有形态可判、没有降级分支
    /// （这是前景收 <c>Color</c> 而不是 <c>Brush</c> 的直接收益）。
    /// </para>
    ///
    /// <para>
    /// <b>它补上的正是背景侧那个"已知的观感限制"</b>：本桥建的是
    /// <c>UIButtonType.System</c>，标题默认用系统 tint 色，所以把底色设成深色时
    /// 标题会看不清 —— 那件事在 <c>Foreground</c> 出现之前无解，现在有解了：
    /// 两者一起用即可（<c>Background</c> 深色 + <c>Foreground</c> 浅色）。
    /// </para>
    ///
    /// <para>
    /// <b>只写 <c>Normal</c> 状态</b>：高亮 / 禁用这些状态由 UIKit 自己决定
    /// （未显式设过的状态通常是回落到 <c>Normal</c> 的值，禁用时系统还会叠自己的灰化处理）。
    /// 这属于 UIKit 的行为细节，本桥不去猜、也不替它铺满所有状态 ——
    /// 铺满就意味着"框架替系统决定禁用态长什么样"，那是另一件事。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 本平台未经真机验证</b>：改动侧的机器没有 iOS 设备/模拟器，这里只有编译期检查。
    /// 特别需要复跑确认的是<b>禁用态与按下态</b>的观感
    /// （即上一段说的"UIKit 自己决定"到底长什么样）。
    /// </para>
    ///
    /// <para>
    /// <b>"不干预"是 <c>SetTitleColor(null, …)</c> 而不是写一个具体颜色</b>：
    /// 把"我们设过的标题色"整个撤掉，让 <c>UIButton</c> 回到它自己的默认取色
    /// （<c>UIButtonType.System</c> 默认就是系统 tint）——
    /// 与背景侧"交还给系统默认外观"同一个立场。
    /// </para>
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } button) return;

        if (color is not { } c)
        {
            // null（不干预）：撤下我们设过的标题色。
            if (!_hasForeground) return;
            _hasForeground = false;
            _appliedForegroundColor = default;
            button.SetTitleColor(null, UIControlState.Normal);
            return;
        }

        if (_hasForeground && _appliedForegroundColor == c) return;

        _hasForeground = true;
        _appliedForegroundColor = c;
        button.SetTitleColor(UIColor.FromRGBA(c.R, c.G, c.B, c.A), UIControlState.Normal);
    }

    // 上报平台原始数据（见 ClickEventArgs）。iOS 的 TouchUpInside 只给 sender、
    // 不给坐标，所以 NativeEvent 传按钮自己 —— 本平台能提供的最完整的一份。
    void Button_TouchUpInside(object? sender, System.EventArgs e)
        => (VirtualView as IButton)?.OnClick(ClickEventArgs.FromNativeEvent(sender, e));

    static void MapContent(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        var content = virtualView.Content ?? string.Empty;
        // 避免重复设置触发不必要的布局
        if (button.Title(UIControlState.Normal) != content)
        {
            button.SetTitle(content, UIControlState.Normal);
        }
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

    static void MapWidth(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        nfloat w = (nfloat)virtualView.Width;
        var frame = button.Frame;
        if (frame.Width != w)
        {
            button.Frame = new CGRect(frame.X, frame.Y, w, frame.Height);
        }
    }

    static void MapHeight(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        nfloat h = (nfloat)virtualView.Height;
        var frame = button.Frame;
        if (frame.Height != h)
        {
            button.Frame = new CGRect(frame.X, frame.Y, frame.Width, h);
        }
    }

    static void MapSetFrame(IButtonHander viewHandler, IButton virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;

        var frame = new CGRect(rect.X, rect.Y, rect.Width, rect.Height);
        if (button.Frame != frame) button.Frame = frame;
    }


    /// <summary>
    /// <see cref="IIntrinsicSizeReporter"/> 的 iOS 落地：<c>UIView.SizeThatFits</c>。
    ///
    /// <para>
    /// <b>为什么只有平台答得出</b>：<c>UIButton</c> 的尺寸由<b>标题字体 + 内容边距（content insets）</b>
    /// 决定 —— <c>IButton</c> 只有 <c>Content</c>，那些输入 Core 一个都没有。
    /// </para>
    ///
    /// <para>
    /// <b>给无约束的可用空间</b>：<c>SizeThatFits</c> 收的是"我最多能给多大"，
    /// 传一个极大的值即是"内容想要多大"。它<b>不读 <c>Frame</c></b>，
    /// 所以与本桥 <c>MapSetFrame</c>（写 <c>button.Frame</c>）不构成回路。
    /// </para>
    ///
    /// <para>
    /// <b>单位</b>：UIKit 的点（point）就是 Core 的逻辑像素 —— <b>不需要换算</b>
    /// （本桥没有 <c>Dpi</c> 层）。
    /// </para>
    ///
    /// <para>
    /// <b>守 <c>NoIntrinsicMetric</c></b>：UIKit 用负数（<c>-1</c>）表示"这一维没有固有尺寸"，
    /// 所以一律按"必须为正且有限"来判定，任何一个不成立就返回 <c>false</c>（= 平台答不出）。
    /// </para>
    /// </summary>
    bool IIntrinsicSizeReporter.TryGetIntrinsicSize(out Size size)
    {
        size = Size.Zero;
        if (PlatformView?.View is not { } button) return false;

        try
        {
            var fits = button.SizeThatFits(new CoreGraphics.CGSize(double.MaxValue, double.MaxValue));

            double w = (double)fits.Width;
            double h = (double)fits.Height;
            // !(x > 0) 同时挡住 0、负数（NoIntrinsicMetric）与 NaN。
            if (!(w > 0) || !(h > 0) || double.IsInfinity(w) || double.IsInfinity(h)) return false;

            size = new Size(w, h);
            return true;
        }
        catch
        {
            // 量不出来按"答不出"处理：Core 退回缺省 0，不抛（本接口在 Measure 的同步链上）。
            return false;
        }
    }
}
