using MicroSugar.Mxui.Media;
using IButtonHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IButton, MicroSugar.Mxui.PlatformView<AppKit.NSButton>>;

namespace MicroSugar.Mxui.macOS;

public class ButtonHandler : ViewHandler<IButton, PlatformView<NSButton>>, IButtonHander, IBackgroundSetter, IForegroundSetter, IIntrinsicSizeReporter
{
    public ButtonHandler()
        : base(ButtonMapper, ButtonCommandMapper)
    {
    }

    // "值没变就别写原生属性"由我们自己记账（理由同 iOS 侧：不拿 NSColor 比相等性）。
    bool _hasBackground;
    Color _appliedColor;

    // 同上，前景另记一份（两个属性各自独立）。
    bool _hasForeground;
    Color _appliedForegroundColor;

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

    protected override PlatformView<NSButton> CreatePlatformElement()
    {
        var button = new NSButton(new CGRect(0, 0, 100, 30))
        {
            BezelStyle = NSBezelStyle.Rounded
        };
        return new PlatformView<NSButton>(button, button.Handle, button.Dispose);
    }

    private EventHandler? _onActivated;
    protected override void ConnectHandler(IButton virtualView, PlatformView<NSButton> platformView)
    {
        // 点击上报：Activated（键盘等价触发的点击也会走这里，与鼠标点击同一信号）
        // → VirtualView.OnClick()（平台 → 虚拟的既定上报模式）。
        if (platformView.View is { } button) button.Activated += _onActivated = WeakViewNotification.Handler(this,
                static (handler, sender, args) => handler.Button_Activated(sender, args),
                static (sender, callback) => ((NSButton)sender).Activated -= callback);
    }

    protected override void DisconnectHandler(IButton virtualView, PlatformView<NSButton> platformView)
    {
        if (platformView.View is { } button) button.Activated -= _onActivated;

        // handler 会被复用，记账归零（平台视图本身由基类 Dispose）。
        _hasBackground = false;
        _appliedColor = default;
        _hasForeground = false;
        _appliedForegroundColor = default;
    }

    /// <summary>
    /// <see cref="IButton.TextStyle"/> 的 macOS 落地：直接写 <c>NSButton.Font</c>
    ///（<c>NSButton</c> 继承自 <c>NSControl</c>，字体就长在控件自己身上 —— 与 iOS 的
    /// <c>TitleLabel</c> 那条路不同）。
    ///
    /// <para>
    /// <b>"不干预"复位成 <c>NSFont.SystemFontOfSize(NSFont.SystemFontSize)</c></b>：
    /// macOS 控件的默认字体<b>就是</b>这份系统字体（13pt），所以写它等价于"没设过" ——
    /// 这也是本仓 macOS 侧 <c>TextBlockHandler</c> / <c>TextBoxHandler</c> 的既有口径。
    /// ⚠️ 这一点与 iOS / Android 不同：那两个平台的按钮默认字体另有来源，
    /// 只能"抓原值再还原"。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 改字体会改变按钮的内容尺寸，但重新测量的时机由 Core 负责
    ///（<c>Button</c> 把失效排在 Handler 下发之后）。
    /// </para>
    /// </summary>
    static void MapTextStyle(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;

        var style = virtualView.TextStyle;
        button.Font = Typography.FontFamilyResolver.UsesNativeDefault(style)
            ? NSFont.SystemFontOfSize(NSFont.SystemFontSize)!
            : AppleFonts.CreateAppKitFont(style);
    }

    /// <summary>
    /// <see cref="IView.Background"/> 的 AppKit 落地。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <c>layer.BackgroundColor</c>。</item>
    /// <item>渐变 / 贴图 / 其它形态 —— <b>降级为不干预</b>（撤下 layer 底色）。
    /// 理由与 iOS 侧同（按钮的 layer 上已有自己的内容层，再插背景子层要连带接管尺寸同步）。</item>
    /// <item><c>null</c>（不干预）—— 撤下 layer 底色并<b>恢复系统按钮边框</b>。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么写 layer 而不是写属性</b>：<c>NSView</c> <b>没有</b>
    /// <c>BackgroundColor</c>（那是 UIKit 才有的）。AppKit 里"这个视图自己有底色"的标准做法
    /// 就是 <c>WantsLayer = true</c> + 给 layer 设 <c>BackgroundColor</c>
    ///（与 <c>PanelHandler</c> 走的是同一条路）。
    /// 注意<b>撤下底色时不收回 <c>WantsLayer</c></b> —— 那与 macOS <c>PanelHandler</c>
    /// 里那条"收回 WantsLayer 会把寄居在 layer 上的其它装饰一起抹掉"的教训是同一条。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 因此同时要关掉 <c>Bordered</c>（这是本平台最反直觉的一步，必读）</b>：
    /// <c>NSButton</c> 的边框（bezel）<b>不是 layer 的一部分</b>，它由 <c>NSButtonCell</c>
    /// 在<b>内容层</b>上自绘，而 layer 的 <c>BackgroundColor</c> 合成在内容层<b>之下</b> ——
    /// 所以只设 layer 底色的话，它会：
    /// (1) 被不透明的 bezel 整块盖住（= 又一次静默失效），或
    /// (2) 从 bezel 与控件边界之间的空隙里露出来，变成一圈奇怪的描边。
    /// 两种都不是"按钮有了背景色"。所以设底色时必须把系统边框让开（<c>Bordered = false</c>），
    /// 让整块矩形由 layer 上色、标题仍由 cell 画在中间。
    /// <b>代价</b>：按钮失去系统边框与按压高亮 —— 这是"让底色真的看得见"与
    /// "保留原生 chrome"之间只能二选一的结果，本平台选择前者（否则这个属性等于没做）。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 本平台的这一处形态未经真机验证</b>：改动侧的机器没有 macOS，
    /// 只有编译期检查。上面 (1)(2) 两种失败模式都是从 AppKit 的合成顺序推出来的，
    /// 请在有 macOS 的机器上复跑确认；若观感与预期不符，把 <c>Bordered</c> 那两句
    /// 拿掉/改回即可 —— 那是唯一需要动的地方。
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

            if (button.Layer is { } existing) existing.BackgroundColor = null;

            // 把系统边框还回去，否则"不干预"会留下一个没有边框的按钮（见方法注释）。
            button.Bordered = true;
            return;
        }

        if (_hasBackground && _appliedColor == c) return;
        _hasBackground = true;
        _appliedColor = c;

        // 让开系统边框，否则底色看不见（见方法注释里那两种失败模式）。
        if (button.Bordered) button.Bordered = false;

        // WantsLayer = true 之后 Layer 才会被创建。
        button.WantsLayer = true;
        if (button.Layer is not { } layer) return;

        // 用 NSColor 过渡再取 CGColor（与 PanelHandler 一致：绕开各 SDK 版本间
        // 有差异的 CGColor 构造 API），颜色空间统一为 sRGB（见 MacColors）。
        layer.BackgroundColor = c.ToNSColor().CGColor;
    }

    /// <summary>
    /// <see cref="IButton.Foreground"/> 的 AppKit 落地：写 <c>NSButton.ContentTintColor</c>。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：<b>一切 <c>Color</c> 值</b> ——
    /// <c>ContentTintColor</c> 收的就是颜色，没有形态可判、没有降级分支。
    /// </para>
    ///
    /// <para>
    /// <b>为什么是 <c>ContentTintColor</c></b>：AppKit 里"给按钮的标题上色"没有
    /// UIKit 那样的 <c>SetTitleColor</c>；官方给的是 <c>contentTintColor</c>
    /// （<c>NSButton.title</c> 与图像一起受它影响）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不走 <c>AttributedTitle</c>（另一条能精确控制标题颜色的路）</b>：
    /// 那要求框架自己构造富文本标题，而 <c>MapContent</c> 设的是
    /// <c>button.Title</c> —— <b>两者会互相清除</b>（设 <c>Title</c> 会把
    /// <c>AttributedTitle</c> 顶掉）。于是"改了文字内容，颜色就没了"，
    /// 而且失效是静默的。用 <c>ContentTintColor</c> 则与 <c>Title</c> 的顺序无关，
    /// 没有这个耦合。
    /// </para>
    ///
    /// <para>
    /// <b>与背景侧的 <c>Bordered = false</c> 是配套的</b>：设了底色时系统边框会被让开
    /// （理由见 <c>SetBackground</c>），此后标题仍由 cell 画在 layer 之上，
    /// <c>ContentTintColor</c> 作用的就是它。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 本平台未经真机验证</b>：改动侧的机器没有 macOS，这里只有编译期检查。
    /// 需要复跑确认两点：
    /// (1) <c>ContentTintColor</c> 在<b>本桥用的这种按钮</b>（<c>NSBezelStyle.Rounded</c>，
    /// 且设过底色时已被置 <c>Bordered = false</c>）上是否真的把标题染上色 ——
    /// 它在某些 bezel 风格下的作用范围与预期不同；
    /// (2) 禁用态的观感（AppKit 会不会无视我们的 tint 自己灰化）。
    /// 若 (1) 不成立，退路是改用 <c>AttributedTitle</c> 并把
    /// <c>MapContent</c> 一起改（见上一段说的耦合）。
    /// </para>
    ///
    /// <para>
    /// <b>"不干预"是置 <c>null</c> 而不是写一个具体颜色</b>：交还给 AppKit 自己的取色。
    /// </para>
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } button) return;

        if (color is not { } c)
        {
            // null（不干预）：撤下 tint，让 AppKit 用自己的默认标题色。
            if (!_hasForeground) return;
            _hasForeground = false;
            _appliedForegroundColor = default;
            button.ContentTintColor = null;
            return;
        }

        if (_hasForeground && _appliedForegroundColor == c) return;

        _hasForeground = true;
        _appliedForegroundColor = c;

        // 用 NSColor 过渡（与背景侧一致：绕开各 SDK 版本间有差异的构造 API），
        // 颜色空间统一为 sRGB（见 MacColors）。
        button.ContentTintColor = c.ToNSColor();
    }

    // 上报平台原始数据（见 ClickEventArgs）。macOS 的 Activated 会把键盘等价触发的点击
    // 与鼠标点击合并上报，且不带"是哪一种"的判据 —— 所以 IsKeyboardOriginated 报 false
    // （宁可漏报不误报，见 ClickEventArgs 的说明），NativeEvent 传 sender。
    void Button_Activated(object? sender, System.EventArgs e)
        => (VirtualView as IButton)?.OnClick(ClickEventArgs.FromNativeEvent(sender, e));

    static void MapContent(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        var content = virtualView.Content ?? string.Empty;
        if (button.Title != content) button.Title = content;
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
    /// <see cref="IIntrinsicSizeReporter"/> 的 macOS 落地：<c>NSView.FittingSize</c>。
    ///
    /// <para>
    /// <b>为什么只有平台答得出</b>：<c>NSButton</c> 的固有尺寸由<b>标题字体 + bezel 样式</b>
    /// （本桥建的是 <c>NSBezelStyle.Rounded</c>）决定 —— 那些输入 Core 一个都没有。
    /// </para>
    ///
    /// <para>
    /// <b><c>FittingSize</c> 与 <c>IntrinsicContentSize</c> 取哪个</b>：取 <c>FittingSize</c> ——
    /// 它是"满足该视图固有尺寸 / 约束的那个大小"，对没有任何约束的离场视图就等于固有尺寸；
    /// 而 <c>IntrinsicContentSize</c> 在没有固有尺寸时返回负的哨兵值，还要额外判一次。
    /// 它<b>不读 <c>Frame</c></b>，所以与本桥 <c>MapSetFrame</c>（写 <c>button.Frame</c>）不构成回路。
    /// </para>
    ///
    /// <para>
    /// <b>单位</b>：AppKit 的点就是 Core 的逻辑像素 —— <b>不需要换算</b>（本桥没有 <c>Dpi</c> 层）。
    /// </para>
    /// </summary>
    bool IIntrinsicSizeReporter.TryGetIntrinsicSize(out Size size)
    {
        size = Size.Zero;
        if (PlatformView?.View is not { } button) return false;

        try
        {
            var fitting = button.FittingSize;

            double w = (double)fitting.Width;
            double h = (double)fitting.Height;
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
