using IButtonHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IButton, MicroSugar.Mxui.PlatformView<System.Windows.Forms.Button>>;
// Core 的 MicroSugar.Mxui.Size / Point 会抢先匹配到裸名 ——
// 因为本文件的命名空间 MicroSugar.Mxui.WinForms 位于 MicroSugar.Mxui <b>之内</b>，
// 外层命名空间优先于 using，所以这两个裸名永远轮不到 System.Drawing。
// 平台侧的同名类型一律走别名。
using WinFormsSize = System.Drawing.Size;
using WinFormsPoint = System.Drawing.Point;

// 只为 BrushExtensions.TryGetSolid 这个扩展方法而引 ——
// 代价是 Brush / Color 两个裸名与 System.Drawing 构成 CS0104 二义，
// 所以本文件里平台侧的同名类型一律写全名（与 PanelHandler 的既有做法一致）。
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.WinForms;

public class ButtonHandler : ViewHandler<IButton, PlatformView<Button>>, IButtonHander, IBackgroundSetter, IForegroundSetter, INativeThemeScope
{
    public ButtonHandler() 
        : base(ButtonMapper, ButtonCommandMapper)
    {
    }

    // 是否往按钮上写过本地底色（= 我们是否"干预"过）。
    // 记这个是为了让"不干预"能精确地还原一次，而不是每次都 ResetBackColor ——
    // ResetBackColor 也会写一遍属性，无谓地触发重绘。handler 会被复用，
    // 所以 DisconnectHandler 里要归零。
    bool _hasLocalBackColor;

    // 同上，但记的是文字色。两个属性各记各的：
    // 用户可能只设了背景、也可能只设了前景，合成一个标志会让"撤下前景"连带撤下背景。
    bool _hasLocalForeColor;
    NativeThemeColors? _scopeColors;

    // 同上，但记的是字体（IButton.TextStyle）。三个属性各记各的，理由同上。
    bool _hasLocalFont;

    public static IPropertyMapper<IButton, IButtonHander> ButtonMapper = new PropertyMapper<IButton, IButtonHander>(ViewHandler.ViewMapper)
    {
        [nameof(IButton.Content)] = MapContent,
        [nameof(IButton.IsEnabled)] = MapIsEnabled,
        [nameof(IButton.Width)] = MapWidth,
        [nameof(IButton.Height)] = MapHeight,

        // 前景键注册在<b>本桥自己的</b> ButtonMapper 上，不在全局 ViewMapper 里 ——
        // 理由见 IForegroundSetter 的类型注释（前景只对内容型控件成立，
        // 八个平台里有一半没有"视图级前景色"这种属性，放进全局上游等于说了一句假话）。
        // 映射体收在 Core 的 ForegroundMapping.Map 里，八个桥共用同一份闸门。
        [nameof(IButton.Foreground)] = ForegroundMapping.Map,

        // 字体同理注册在本桥自己的 ButtonMapper 上，落地是下面那个映射体
        //（各桥的落地方式不同：WinForms 走 GDI Font、WinUI 走四个依赖属性……）。
        [nameof(IButton.TextStyle)] = MapTextStyle,
    };

    public static ICommandMapper<IButton, IButtonHander> ButtonCommandMapper = new CommandMapper<IButton, IButtonHander>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<Button> CreatePlatformElement()
    {
        Button button = new();
        return new ControlPlatformView<Button>(button);
    }

    protected override void ConnectHandler(IButton virtualView, PlatformView<Button> platformView)
    {
        // 点击上报：原生事件 → VirtualView.OnClick()（平台 → 虚拟的既定上报模式，
        // 与 WindowHandler 的 FormClosing → OnClosing 同一结构）。
        if (platformView.View is { } button) button.Click += Button_Click;
    }

    protected override void DisconnectHandler(IButton virtualView, PlatformView<Button> platformView)
    {
        if (platformView.View is { } button) button.Click -= Button_Click;

        // 平台视图会被 Dispose、下一次绑定重建一个新的（见 ViewHandler.DisconnectHandler），
        // 所以这里只要把"我干预过"这个记账清掉即可，不必去还原那个已经死掉的控件。
        _hasLocalBackColor = false;
        _hasLocalForeColor = false;
        _hasLocalFont = false;
        _scopeColors = null;
    }

    /// <summary>
    /// <see cref="IButton.TextStyle"/> 的 WinForms 落地。
    ///
    /// <para>
    /// 与 <c>TextBlockHandler.MapTextStyle</c> 同一套语义：<see cref="GdiFonts.FromDescriptor"/>
    /// 对"默认描述符"返回 <c>null</c>（= 不干预），此时撤下本地值交还平台默认字体；
    /// 否则把 GDI <c>Font</c> 写上（该 Font 由 <see cref="GdiFonts"/> 的缓存持有，不归本类释放）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>改字体会改变内容尺寸</b>，但重新测量的时机由 Core 负责（<c>Button</c> 把失效排在
    /// Handler 下发之后，见 <see cref="IButton.TextStyle"/>）；本方法只管写字体。
    /// </para>
    /// </summary>
    static void MapTextStyle(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;

        var handler = (ButtonHandler)viewHandler;
        var font = GdiFonts.FromDescriptor(virtualView.TextStyle);
        if (font is null)
        {
            // 默认实例（不干预）：撤下本地值，交还平台默认字体。
            if (!handler._hasLocalFont) return;
            handler._hasLocalFont = false;
            button.ResetFont();
            return;
        }

        if (handler._hasLocalFont && ReferenceEquals(button.Font, font)) return;

        handler._hasLocalFont = true;
        button.Font = font;
    }

    /// <summary>
    /// <see cref="IView.Background"/> 的 WinForms 落地。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <c>Button.BackColor</c>。
    /// 实测（2026-09-16 探针，纯红按钮着色率）：<c>FlatStyle</c> 为 <c>Standard</c> /
    /// <c>Flat</c> / <c>Popup</c> 时 <c>BackColor</c> 都真的画出来（93%~95% 着色率，
    /// 差额是按钮文字），<b>只有 <c>FlatStyle.System</c> 会被系统视觉样式吞掉（0%）</b>。
    /// 本桥建的是默认的 <c>Standard</c>，所以不需要为了"让背景生效"去改 <c>FlatStyle</c>
    /// —— 改了会连带换掉按钮的整套外观（边框、圆角、按压态），代价远大于收益。
    /// 但使用者若自己把 <c>FlatStyle</c> 设成 <c>System</c>，底色就会失效 ——
    /// 这是 WinForms 的平台行为，框架如实透传、不做拦截。</item>
    /// <item>渐变 / 贴图 / 其它形态 —— <b>降级为不干预</b>（撤下底色，回到平台默认外观）。
    /// 原因：WinForms 的 <c>Button</c> <b>自己画满整个矩形</b>（文字也由它画），
    /// 而 <c>Paint</c> 事件发生在按钮自绘<b>之后</b> —— 在那里铺渐变会把按钮文字整个盖住。
    /// 要支持只能派生一个按钮类把 <c>OnPaint</c> 完全接管（连文字、焦点框、按压态一起自己画），
    /// 等于放弃系统按钮的观感，不是"加一个背景"该付的代价。
    /// 容器侧不存在这个问题：<c>Panel</c> 本来就不画内容，所以那边挂了自绘
    /// （见 <c>PanelHandler.SetBackground</c> 对渐变的处理）。</item>
    /// <item><c>null</c>（不干预）—— 撤下底色，回到 <see cref="Control.DefaultBackColor"/>。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么"不干预"是 <c>ResetBackColor</c> 而不是像容器那样设成透明</b>：
    /// 容器那边设透明，是为了不让 WinForms 的 <b><c>BackColor</c> 值继承</b>把父层画的渐变
    /// 整块盖住（那一长段理由见 <c>PanelHandler.SetBackground</c>）；
    /// 而按钮本来就自己铺满整个矩形、不承担"让父层透出来"这个角色，
    /// 所以对它而言"撤下本地值、回到平台默认底色"才是正确的"不干预"。
    /// </para>
    ///
    /// <para>
    /// <b>参数类型写全名</b>：本文件 using 了 <c>MicroSugar.Mxui.Media</c>，
    /// 它与 <c>System.Drawing</c> 都有 <c>Brush</c> / <c>Color</c>，构成 CS0104 二义。
    /// 与 <c>PanelHandler</c> 同名成员的写法保持一致。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(MicroSugar.Mxui.Media.Brush? brush)
    {
        if (PlatformView?.View is not { } button) return;

        if (!brush.TryGetSolid(out var c))
        {
            // null（不干预）/ 渐变 / 贴图 / 认不出的形态：收敛到同一个动作 —— 撤下底色。
            // 后三者在此没有行为差别，因为它们在使用者眼里都是"这个填充在本平台没有视觉效果"
            //（见 IBackgroundSetter 的支持列表）。
            if (!_hasLocalBackColor) return;
            _hasLocalBackColor = false;
            if (_scopeColors is { } scope) button.BackColor = scope.Button; else button.ResetBackColor();
            return;
        }

        var color = System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B);

        // 值没变就不写 —— 重复赋值会触发无谓的重绘（见 IBackgroundSetter 的实现要求）。
        if (button.BackColor == color) return;

        _hasLocalBackColor = true;
        button.BackColor = color;
    }

    void INativeThemeScope.SetThemeScope(ThemeVariant? variant)
    {
        _scopeColors = NativeThemeColors.For(variant);
        if (PlatformView?.View is not { } button) return;
        if (!_hasLocalForeColor) { if (_scopeColors is { } scope) button.ForeColor = scope.Text; else button.ResetForeColor(); }
        if (!_hasLocalBackColor) { if (_scopeColors is { } scope) button.BackColor = scope.Button; else button.ResetBackColor(); }
    }

    /// <summary>
    /// <see cref="IButton.Foreground"/> 的 WinForms 落地。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：<b>一切 <c>Color</c> 值</b> ——
    /// <c>Button.ForeColor</c> 本身就是个颜色，所以这里<b>没有任何降级分支</b>。
    /// 这正是前景收 <c>Color</c> 而不是 <c>Brush</c> 的直接收益：
    /// 背景那边要走 <c>TryGetSolid</c> 判形态、判不出来还得撤下，前景这边不需要判。
    /// </para>
    ///
    /// <para>
    /// <b>实测记录（2026-09-16，<c>btn-fg-probe</c>：黑窗口 + 红底 + 纯蓝前景，
    /// 四类像素互不混淆）</b>：
    /// <list type="bullet">
    /// <item><b><c>ForeColor</c> 真的画出来</b>：<c>FlatStyle</c> 为 <c>Standard</c>（本桥默认）/
    /// <c>Flat</c> / <c>Popup</c> 时，按钮矩形内分别命中 1657 / 1344 / 776 个纯蓝像素；
    /// 未设前景的对照格文字落在"系统默认色"两列里（近白 1580 / 近黑 1039，
    /// 前者还含 <c>Standard</c> 样式自带的 3D 高光环）。
    /// ⇒ <b>不需要为了"让前景生效"去改 <c>FlatStyle</c></b>（背景侧是同一个结论）。</item>
    /// <item><b><c>FlatStyle.System</c> 会连前景一起吞掉</b>（纯蓝 14 像素 ≈ 0，
    /// 文字改用系统默认色）—— 与它对 <c>BackColor</c> 的行为完全一致（纯红 17 像素 ≈ 0）。
    /// 平台行为，框架如实透传、不做拦截。</item>
    /// <item><b>禁用态不禁我们管，而且结果正是想要的</b>：<c>Enabled = false</c> 时平台
    /// <b>无视</b> <c>ForeColor</c>、自己画成灰字（纯蓝像素 = 0）。
    /// 于是"灰着的按钮看起来还是灰的"在本平台自动成立，框架不需要为禁用态写任何补偿
    /// （这一点与 Android 相反，见那边的注释）。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>alpha 通道</b>：与背景同一立场 —— GDI 的文字绘制只认 RGB，
    /// 半透明前景在本平台不会与底色混合。各平台对这个通道的处理不一致，
    /// 是平台能力差异而非本属性的语义差异（同 <see cref="IView.Background"/> 的说明）。
    /// </para>
    ///
    /// <para>
    /// <b>"不干预"是 <c>ResetForeColor</c> 而不是设成黑色</b>：与背景侧
    /// <c>ResetBackColor</c> 同一个理由 —— 交还给 <see cref="Control.DefaultForeColor"/>，
    /// 而不是替用户挑一个具体颜色。
    /// </para>
    ///
    /// <para>
    /// <b>参数类型写全名</b>：本文件 using 了 <c>MicroSugar.Mxui.Media</c>，
    /// 它与 <c>System.Drawing</c> 都有 <c>Brush</c> / <c>Color</c>，构成 CS0104 二义
    /// （与 <c>SetBackground</c> 相同的处理）。
    /// </para>
    /// </summary>
    void IForegroundSetter.SetForeground(MicroSugar.Mxui.Media.Color? color)
    {
        if (PlatformView?.View is not { } button) return;

        if (color is not { } c)
        {
            // null（不干预）：撤下本地值，回到平台默认前景色。
            if (!_hasLocalForeColor) return;
            _hasLocalForeColor = false;
            if (_scopeColors is { } scope) button.ForeColor = scope.Text; else button.ResetForeColor();
            return;
        }

        var foreColor = System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B);

        // 值没变就不写 —— 重复赋值会触发无谓的重绘（见 IForegroundSetter 的实现要求）。
        if (_hasLocalForeColor && button.ForeColor == foreColor) return;

        _hasLocalForeColor = true;
        button.ForeColor = foreColor;
    }

    // 上报平台原始数据（见 ClickEventArgs）。WinForms 的 Click 只给 sender、
    // 不给坐标，所以 NativeEvent 传按钮自己 —— 这是本平台能提供的最完整的一份。
    void Button_Click(object? sender, EventArgs e)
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

    static void MapWidth(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        // Core 给的是逻辑像素，WinForms 的 Width 收的是物理像素 —— 换算收在 Dpi 里。
        int w = Dpi.ToDevice(button, virtualView.Width);
        if (button.Width != w) button.Width = w;
    }

    static void MapHeight(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        int h = Dpi.ToDevice(button, virtualView.Height);
        if (button.Height != h) button.Height = h;
    }

    static void MapSetFrame(IButtonHander viewHandler, IButton virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;

        int x = Dpi.ToDevice(button, rect.X);
        int y = Dpi.ToDevice(button, rect.Y);
        int w = Dpi.ToDevice(button, rect.Width);
        int h = Dpi.ToDevice(button, rect.Height);
        if (button.Location != new WinFormsPoint(x, y)) button.Location = new WinFormsPoint(x, y);
        if (button.Size != new WinFormsSize(w, h)) button.Size = new WinFormsSize(w, h);
    }

    // ⚠️ 本桥【刻意不实现】IIntrinsicSizeReporter —— WinForms 量不出"内容固有尺寸"。
    //
    // 实测（2026-09-29，仓库外探针 net10.0-windows + 真建 System.Windows.Forms.Button）：
    // Control.PreferredSize 与 GetPreferredSize(...) 都【被控件当前的 Size 污染】——
    // GetPreferredSize(Size.Empty) / (0,0) / (int.MaxValue, int.MaxValue) 三种写法结果完全相同：
    //
    //     Text="确定"   Size= 10x10  →  39 x 27
    //     Text="确定"   Size=300x90  → 300 x 90      ← 直接回声当前 Size
    //     Text=""（空） Size= 10x10  →  10 x 10      ← 同上
    //     Text=""（空） Size=300x90  → 300 x 90      ← 同上
    //
    // 而 MapSetFrame 每趟布局都会写 button.Size = Core 算出来的框 —— 于是"量"读到的就是
    // "画"上一次留下的结果，构成回路：尺寸自我固化（空文字按钮会永远停在第一趟布局的框上，
    // Panel 里更会把它撑成整块客户区）。那比"缺省 0"坏得多，所以本桥选择【不接入】，
    // 即回到"缺省尺寸按 0"的既有行为 —— 正是 IIntrinsicSizeReporter 的可降级语义允许的。
    //
    // 将来若要补：可行方向是"另建一个从不改尺寸的探针按钮，把 Text / Font / FlatStyle /
    // Padding 复制过去再量"。但那把"量与画同源"换成了"复制得全不全"，且空文字下仍会
    // 回声探针按钮的默认尺寸 —— 需要单独立项评估，不能顺手做。
    //
    // 对照：GTK3 的 gtk_widget_get_preferred_size() 是【分配无关】的（当前分配另有
    // gtk_widget_get_allocated_size），所以 GTK 桥可以直接用。
}
