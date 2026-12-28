using Gtk;
using MicroSugar.Mxui.Media;
using IPopupHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPopup, MicroSugar.Mxui.PlatformView<Gtk.Popover>>;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// Core <see cref="IPopup"/> 的 GTK4 落地：原生 <c>Gtk.Popover</c>。
///
/// <para>
/// 选 <c>Gtk.Popover</c> 而不是"无边框窗口"的理由：它是 GTK4 的<b>一等浮层</b> ——
/// 自带 <c>autohide</c>（轻量关闭）、箭头、相对父控件定位与自动翻转。
/// 这些恰好是 <see cref="IPopup"/> 契约里最贵的两件事，用原生原语几乎是免费的。
/// </para>
///
/// <para>
/// <b>本平台对契约的兑现程度</b>：
/// <list type="bullet">
/// <item><see cref="IPopup.StaysOpen"/> → 普通原生内容使用 <c>SetAutohide(!StaysOpen)</c>；
/// 自绘弹层由共享菜单族管理轻关闭，宿主保持 non-autohide。</item>
/// <item><see cref="IPopup.HasArrow"/> → <c>SetHasArrow</c>，<b>完全支持</b>。</item>
/// <item>四条边（<see cref="PopupPlacement.Bottom"/> / <see cref="PopupPlacement.Top"/> /
/// <see cref="PopupPlacement.Left"/> / <see cref="PopupPlacement.Right"/>）→
/// <c>SetPosition</c>，<b>完全支持</b>。</item>
/// <item><see cref="PopupPlacement.Relative"/> / <see cref="PopupPlacement.Center"/> →
/// <b>不支持</b>，降级为 <see cref="PopupPlacement.Bottom"/>。
/// GTK4 的 popover 必须吸附到父控件的某条边，没有"覆盖"或"居中"这两种摆法。</item>
/// <item><see cref="IPopup.FlipOnOverflow"/> → <b>本平台不读</b>：GTK4 放不下时
/// 总是自己翻转，没有关得掉的开关。契约要求"缺键不映射"，所以这里静默忽略，不抛异常。</item>
/// <item><b>透明背景</b> → <b>支持</b>（2026-09-18 补）：填充照旧落内容根；填充不保证
/// 不透明时把 popover 宿主自身的主题底色一并清掉（display 级 CSS + 专属 class），
/// 让"内容根透明"真的透出浮层后面。见 <see cref="ApplyPopoverTransparentCss"/> 的段注释。</item>
/// <item><b>宿主描边的显隐</b> → <b>支持</b>（2026-09-18 补，见
/// <see cref="IPopupBorderSetter"/>）：GTK4 的 popover 由主题给一圈 1px 描边，
/// 而 WinUI / Android / Wasm 的原生浮层自己什么都不画 —— 内容根自己画了
/// <see cref="Border"/> 时这里会多出第二圈线。<c>SetBorderVisible(false)</c>
/// 把这圈线去掉（display 级 CSS + 专属 class），各平台观感由此拉齐。</item>
/// </list>
/// </para>
/// </summary>
public class PopupHandler : ViewHandler<IPopup, PlatformView<Popover>>, IPopupHandler, IBackgroundSetter, IPopupBorderSetter
{
    // popover 的 closed 信号订阅。存成字段是为了 Disconnect 时能精确摘掉 ——
    // 与 WindowHandler 的 _onCloseRequest 同一套做法：GTK4 的信号委托不按值去重，
    // 每次 new 一个 lambda 去 -= 是摘不掉的，会留下悬挂回调（窗口关了还在回调 Core）。
    GObject.SignalHandler<Popover>? _onClosed;
    GObject.SignalHandler<Widget>? _onPlacementMap;
    EventControllerKey? _drawingKeys;
    GObject.ReturningSignalHandler<EventControllerKey, EventControllerKey.KeyPressedSignalArgs, bool>? _onDrawingKeyPressed;
    GObject.SignalHandler<EventControllerKey, EventControllerKey.KeyReleasedSignalArgs>? _onDrawingKeyReleased;
    GObject.SignalHandler<Gdk.Surface,Gdk.Surface.LayoutSignalArgs>? _onPlacementLayout;
    Gdk.Surface? _placementSurface;
    int _connectionGeneration;
    long _openSerial;
    bool _openRequested;

    // Scene preparation and animation completion can run inside GTK snapshot.
    // Keep managed acknowledgements synchronous, but never mutate native widgets
    // there. A recycled handler must not execute work for its previous popover.
    void RunNative(System.Action action)
    {
        var generation = _connectionGeneration;
        var view = VirtualView;
        var popover = PlatformView?.View;
        Gtk4NativeDrawingPhase.Run(() =>
        {
            if (generation == _connectionGeneration && ReferenceEquals(view, VirtualView) &&
                popover is not null && ReferenceEquals(popover, PlatformView?.View)) action();
        });
    }
    private void UnbindPlacementSurface()
    {
        if (_placementSurface is not null && _onPlacementLayout is not null) _placementSurface.OnLayout -= _onPlacementLayout;
        _placementSurface=null; _onPlacementLayout=null;
    }
    private void BindPlacementSurface()
    {
        var surface=PlatformView?.View?.GetSurface();
        if (surface is not null && !ReferenceEquals(surface,_placementSurface))
        {
            UnbindPlacementSurface(); _placementSurface=surface;
            var generation = _connectionGeneration;
            _onPlacementLayout=(_,_)=> { if (generation == _connectionGeneration) ReportPlacement(); }; surface.OnLayout+=_onPlacementLayout;
        }
        ReportPlacement();
    }
    private void ReportPlacement()
    {
        if (VirtualView is not IPopup { IsOpen:true } view || view is not IPopupPlacementFeedback ||
            GetWidget(view.Child?.Handler) is not { } child || GetWidget(view.PlacementTarget?.Handler) is not { } anchor ||
            child.GetNative() is not { } from || from is not Widget fromWidget || anchor.GetNative() is not { } to || to is not Widget toWidget ||
            from.GetSurface() is not { } fromSurface || to.GetSurface() is not { } toSurface ||
            !child.TranslateCoordinates(fromWidget,0,0,out var x,out var y)) return;
        from.GetSurfaceTransform(out var fx,out var fy); x-=fx; y-=fy;
        if (!fromSurface.TranslateCoordinates(toSurface,ref x,ref y)) return;
        to.GetSurfaceTransform(out var tx,out var ty);
        if (!toWidget.TranslateCoordinates(anchor,x+tx,y+ty,out x,out y)) return;
        PopupPlacementFeedback.Report(view,new Rect(Dpi.ToDip(x,anchor),Dpi.ToDip(y,anchor),Dpi.ToDip(child.GetWidth(),anchor),Dpi.ToDip(child.GetHeight(),anchor)));
    }

    public PopupHandler() : base(PopupMapper, PopupCommandMapper) { }

    public static IPropertyMapper<IPopup, IPopupHandler> PopupMapper = new PropertyMapper<IPopup, IPopupHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IPopup.Child)] = MapChild,
    };

    public static ICommandMapper<IPopup, IPopupHandler> PopupCommandMapper = new CommandMapper<IPopup, IPopupHandler>(ViewHandler.ViewCommandMapper)
    {
        [PopupCommands.Open] = MapOpen,
        [PopupCommands.Close] = MapClose,
        [nameof(IPopup.IsPopupSupported)] = MapIsPopupSupported,
        // ⚠️ 浮层**必须**自己接 SetFrame：原生 popover 只按"子控件的自然尺寸"定大小，
        // 而本桥的容器宿主平时 Measure 写死返回 1（从不自报大小，见 Layout.Measure）。
        // 不接这一条，浮层就会被量成 1×1，内容全被裁掉 —— 表现正是"浮层开了但里面什么都没有"。
        // 窗口没有这个问题：窗口大小由平台给，内容宿主铺满即可。
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<Popover> CreatePlatformElement()
    {
        // GTK4 一律用 xxx_new() 工厂，没有参数化构造（与 GtkWindow.New() 同源）。
        var popover = Popover.New();
        return new PlatformView<Popover>(popover, popover.Handle.DangerousGetHandle(),
            () => Gtk4NativeDrawingPhase.Run(popover.Dispose));
    }

    protected override void ConnectHandler(IPopup virtualView, PlatformView<Popover> platformView)
    {
        // 轻量关闭（点外部 / Esc）在 GTK4 侧完全由 autohide 负责，关掉时只发 closed 信号。
        // 这一路必须回报给 Core —— 否则 IPopup.IsOpen 会一直停在 true，
        // 下一次 Open() 被"幂等"挡住，浮层从此再也打不开。
        // ⚠️ `PlatformView<T>.View` 声明为 `T?`（`base.View as T`），所以解引用前必须守卫 ——
        // 本仓八个桥一律写 `if (platformView.View is { } x)`，直接 `.View.` 在 Debug 下是 CS8602 错误。
        if (platformView.View is not { } popover) return;

        _connectionGeneration++;
        _openRequested = false;
        var generation = _connectionGeneration;

        _onClosed = (_, _) =>
        {
            if (generation != _connectionGeneration) return;
            _openRequested = false; _openSerial++;
            UnbindPlacementSurface(); virtualView.OnClosed(EventArgs.Empty);
        };
        popover.OnClosed += _onClosed;
        _onPlacementMap=(_,_)=> { if (generation == _connectionGeneration) BindPlacementSurface(); }; popover.OnMap+=_onPlacementMap;

        if (virtualView is IPopupDrawingSurface)
            RunNative(() => ConnectDrawingKeys(popover, virtualView));

        // 描边显隐要在这里补一次：本能力不是依赖属性，装配时没有映射通道会把它重放一遍
        //（透明底那边靠 SetBackground 映射自动重放，本能力没有对应的键）。
        // 平台视图可能是刚新建的（旧 popover 上挂过的 display 级 provider 随之消失），所以必须重挂。
        RunNative(() => ApplyPopoverBorderlessCss(popover, !_borderVisible));
    }

    private void ConnectDrawingKeys(Popover popover, IPopup view)
    {
        // The window controller only sees events on its own GtkNative surface.
        // A separate drawing popup needs its own capture before GTK or the IME handles the key.
        var controller = _drawingKeys = EventControllerKey.New();
        controller.SetPropagationPhase(PropagationPhase.Capture);
        _onDrawingKeyPressed = (_, args) =>
        {
            var window = FindOpenPopupWindow(view);
            if (window is null) return false;
            // Selecting an item or running a command can destroy the popup.
            // Keep native widgets alive until GTK returns from key dispatch.
            using var nativePhase = Gtk4NativeDrawingPhase.Enter();
            return WindowHandler.RouteKeyPressed(window, args.Keyval, args.State);
        };
        _onDrawingKeyReleased = (_, args) =>
        {
            var window = FindOpenPopupWindow(view);
            if (window is null) return;
            using var nativePhase = Gtk4NativeDrawingPhase.Enter();
            WindowHandler.RouteKeyReleased(window, args.Keyval, args.State);
        };
        controller.OnKeyPressed += _onDrawingKeyPressed;
        controller.OnKeyReleased += _onDrawingKeyReleased;
        popover.AddController(controller);
    }

    private IWindow? FindOpenPopupWindow(IPopup view)
    {
        if (!view.IsOpen || !ReferenceEquals(view, VirtualView)) return null;
        for (var parent = view.Parent; parent is not null; parent = parent.Parent)
            if (parent is IWindow window) return window;
        return null;
    }

    protected override void DisconnectHandler(IPopup virtualView, PlatformView<Popover> platformView)
    {
        // 先摘字段、再解引用原生控件：即使此刻取不到控件，委托字段也必须清掉 ——
        // 否则 handler 被复用到下一个视图时还挂着上一轮的 lambda（窗口关了还在回调 Core）。
        _connectionGeneration++; _openSerial++; _openRequested = false;
        var onClosed = _onClosed; _onClosed = null;
        var onMap = _onPlacementMap; _onPlacementMap = null;
        var drawingKeys = _drawingKeys; _drawingKeys = null;
        var onKeyPressed = _onDrawingKeyPressed; _onDrawingKeyPressed = null;
        var onKeyReleased = _onDrawingKeyReleased; _onDrawingKeyReleased = null;
        var surface = _placementSurface; _placementSurface = null;
        var onLayout = _onPlacementLayout; _onPlacementLayout = null;
        var backgroundProvider = _popoverBackgroundProvider; _popoverBackgroundProvider = null;
        var borderProvider = _popoverBorderProvider; _popoverBorderProvider = null;
        _borderVisible = true;

        if (platformView.View is not { } popover) return;

        // Capture this connection's native references. The handler may already
        // belong to a new popup when GTK leaves the current snapshot.
        Gtk4NativeDrawingPhase.Run(() =>
        {
            if (onClosed is not null) popover.OnClosed -= onClosed;
            if (onMap is not null) popover.OnMap -= onMap;
            if (drawingKeys is not null)
            {
                drawingKeys.OnKeyPressed -= onKeyPressed!;
                drawingKeys.OnKeyReleased -= onKeyReleased!;
                popover.RemoveController(drawingKeys);
                drawingKeys.Dispose();
            }
            if (surface is not null && onLayout is not null) surface.OnLayout -= onLayout;
            RemovePopoverProvider(popover, backgroundProvider);
            RemovePopoverProvider(popover, borderProvider);
            popover.RemoveCssClass(TransparentCssClass);
            popover.RemoveCssClass(BorderlessCssClass);
            popover.SetAutohide(false); popover.Popdown(); popover.SetVisible(false);
            Gtk4RetiredWidgets.Retire(popover);
            popover.SetChild(null);
            if (popover.GetParent() is not null) popover.Unparent();
        });
    }

    static Popover? GetPopover(IPopupHandler? handler) => handler?.PlatformView?.View;

    static Widget? GetWidget(IViewHandler? handler) => handler?.PlatformView?.View as Widget;
    // —— 背景填充：浮层自己没有表面，画在内容根上（2026-09-18 补）——
    //
    // 八个平台的原生浮层**都没有"自己的背景槽"**：浮层不进视觉树、本体不画任何东西，
    // 背景一律由**内容**承担（WinUI 的原生 Popup 甚至是 FrameworkElement 而不是 Control，
    // 连 Background 属性都不存在）。所以 `IPopup.Background` 的落点只能是**浮层内容根**，
    // 与 WindowHandler 那条"窗口没有 Background 就画在内容根上"是同一条处置。
    //
    // 实现上**不重做一遍画刷换算**，而是把填充**转交给内容根自己的 handler** ——
    // 内容根是容器时它本来就声明了 IBackgroundSetter（八平台 PanelHandler 都声明），
    // 于是零换算、零第二份实现，还顺带继承了它那套本平台特有的处理
    //（圆角填充叠加层、alpha 降级、渐变/贴图能力差异……自己重写一遍必然漏掉其中几样）。
    // 这与 WindowHandler 里"复用面板侧那一个转换出口……不留第二份实现，
    // 避免又出现'一边支持一边不支持'"是同一条理由。
    //
    // 边界：内容根不是容器、或它的 handler 不支持背景时静默不生效 ——
    // 与 WindowHandler 的"内容根不是 Panel 就返回"完全同款。
    // 语义提醒：`Popup.Background` 与内容根自己的 `Background` 因此是**同一个出口**
    //（后设的压过先设的），二者不要同时用。
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        RunNative(() =>
        {
            ApplyContentBackground(VirtualView as IPopup);
            ApplyPopoverTransparentCss(PlatformView?.View, NeedsTransparentHost(brush));
        });
    }

    static void ApplyContentBackground(IPopup? view)
    {
        if (view is null) return;
        if (view.Child?.Handler is IBackgroundSetter setter) setter.SetBackground(view.Background);
    }

    // —— 浮层宿主的透明底（2026-09-18 补，"透明背景"缺口）——
    //
    // 背景（含透明填充）画在内容根上（见上面 ApplyContentBackground），但 popover 自身
    // 还有主题给的底色与箭头填充 —— 内容根透明时透出来的是主题底，不是浮层后面的东西。
    // 所以"透明"要成立，必须把 popover 宿主自己的底色一并清掉。
    //
    // 触发时机由 NeedsTransparentHost 判定：只有"内容根不保证铺满不透明"的填充才清底
    //（透明 / 半透明纯色、一切渐变与贴图）；纯不透明纯色时主题底反正看不见，不干预 ——
    // 保留主题的圆角、阴影等外观。Background 为 null（"不干预"语义）同样不动主题。
    //
    // ★ 为什么必须挂 **display 级** provider（AddProviderForDisplay）而不是与 PanelHandler
    // 同款的 context 级（AddProvider）：gtk_style_context_add_provider 只作用于
    // 挂上去的那一个 context —— GTK4 里 popover 的可见表面画在**子节点**
    // <c>popover > contents</c> / <c>popover > arrow</c> 上（Default 主题的规则就是
    // <c>popover > contents { ... }</c>），context 级 provider 根本命中不了它们，
    // 写了就是"看起来做了、实际没效果"。display 级 + 专属 class（.mxui-popup-transparent）
    // 把作用域收窄到本浮层，不影响其他 popover。
    //
    // 降级边界（写明"做不到"的部分）：主题画在更深层节点上的背景、以及浮层的
    // 阴影（box-shadow）与描边（border）不在本处理的干预范围内 —— 阴影/描边属于
    // 浮层的"轮廓观感"，清了它们等于接管整套 popover 外观，超出"透明背景"的本意。

    /// <summary>给本浮层打的专属 class，配合 <see cref="TransparentCss"/> 把 display 级规则收窄到本浮层。</summary>
    internal const string TransparentCssClass = "mxui-popup-transparent";

    /// <summary>
    /// 清底规则：popover 自身 + 箭头 + contents 三个节点都清。
    /// <c>background-image: none</c> 一并写 —— 有的主题底色走 background-image（渐变）。
    /// </summary>
    const string TransparentCss =
        "popover.mxui-popup-transparent, popover.mxui-popup-transparent > arrow, " +
        "popover.mxui-popup-transparent > contents { background-color: transparent; background-image: none; }";

    // display 级 provider。存字段为了精确摘除 —— display 是全局样式表，
    // 只加不摘会让规则随 handler 复用单调堆积（与 PanelHandler 防堆积同一条纪律）。
    CssProvider? _popoverBackgroundProvider;

    static void RemovePopoverProvider(Popover popover, CssProvider? provider)
    {
        if (provider is null) return;
        Gtk.StyleContext.RemoveProviderForDisplay(popover.GetDisplay(), provider);
        provider.Dispose();
    }

    /// <summary>
    /// 判定这份填充是否要求清掉浮层宿主自己的底色。判定规则与降级说明见上面的段注释。
    /// </summary>
    static bool NeedsTransparentHost(Brush? brush) => brush switch
    {
        null => false,
        SolidColorBrush solid => solid.Color.A != 255,
        _ => true,
    };

    /// <summary>
    /// 挂上 / 摘下"浮层宿主透明底"。popover 由调用方传入而不是内部取 PlatformView ——
    /// 断开连接时基类已把 PlatformView 置空（与 GTK4 WindowHandler.ApplyCss 同一条坑）。
    /// </summary>
    void ApplyPopoverTransparentCss(Popover? popover, bool clear)
    {
        if (popover is null) return;

        // 先摘：display 级 provider 不摘会跨 handler 复用残留（见字段注释）。
        if (_popoverBackgroundProvider is not null)
        {
            Gtk.StyleContext.RemoveProviderForDisplay(popover.GetDisplay(), _popoverBackgroundProvider);
            _popoverBackgroundProvider.Dispose();
            _popoverBackgroundProvider = null;
        }

        if (clear)
        {
            popover.AddCssClass(TransparentCssClass);

            var provider = Gtk.CssProvider.New();
            provider.LoadFromString(TransparentCss);
            Gtk.StyleContext.AddProviderForDisplay(popover.GetDisplay(), provider,
                (uint)Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
            _popoverBackgroundProvider = provider;
        }
        else if (popover.HasCssClass(TransparentCssClass))
        {
            popover.RemoveCssClass(TransparentCssClass);
        }
    }

    // —— 浮层宿主描边的显隐（2026-09-18 补，"各平台观感统一"缺口）——
    //
    // 背景（含透明填充）与描边是两件事，本段只管后者，所以与上面那段各挂一个 provider。
    // GTK4 的 popover 由主题给一圈 1px 描边（Default 主题的 popover > contents 规则），
    // 而 WinUI / Android / Wasm 的原生浮层自己什么都不画 —— 内容根自己画了 Border 的界面
    // （Sample 的 PopupWindow 正是如此）在 GTK4 上会多出第二圈线。
    //
    // ★ 与透明底那段同款：必须挂 **display 级** provider，因为要命中的是
    // <c>popover > contents</c> 这个<b>子节点</b>（理由见上面那段注释），
    // context 级 provider 命中不了它。选择器一并写上 popover 自己 ——
    // 不同 GTK 版本把描边画在哪一层不完全一致，两条都覆盖才稳。
    //
    // ★ 为什么两组 CSS 能同时挂 display：它们碰的是<b>不相交</b>的属性组
    //（background-* vs border-*）。CSS 的 cascade 只在"同一个属性被两条规则同时声明"
    // 时才需要分优先级，这里不存在那种冲突，所以两个 provider 都用 Application 优先级即可。
    //
    // ★ 为什么默认不动它：那圈线是平台自己的视觉语言，框架不擅自替用户改写 ——
    // 与"色键透明必须 opt-in"（见 WinForms PopupExtensions.SetTransparencyKey）同一条纪律。
    // 不调用 SetPopupBorderVisible = 主题原样。
    //
    // 降级边界（写明"做不到"的部分）：本处理清的是<b>宿主自己画的那圈轮廓</b> ——
    // 描边，以及主题与描边同源的那道阴影。更深的主题装饰不在干预范围内。
    //
    // ★ 阴影为什么必须一起清（这是实测补上的一条）：GTK4 的 Default 主题把两者
    // 写在同一条规则上（原文见 BorderlessCss 的注释），而那道阴影的偏移是<b>向下</b>的
    //（0 1px 2px）。只清 border 时，它会单独留在浮层底部，看上去仍是一道"底边" ——
    // 实测症状正是"其余三边干净了，底边还在"。

    /// <summary>描边显隐的专属 class，配合 <see cref="BorderlessCss"/> 把 display 级规则收窄到本浮层。</summary>
    internal const string BorderlessCssClass = "mxui-popup-borderless";

    /// <summary>
    /// 清描边与阴影的规则。
    ///
    /// <para>
    /// <b>节点必须覆盖三层</b>：<c>popover</c> 自己、<c>&gt; contents</c>、<c>&gt; arrow</c>。
    /// GTK4 的 Default 主题原文是
    /// <c>popover.background &gt; arrow, popover.background &gt; contents { border: 1px solid rgba(0, 0, 0, 0.75); box-shadow: 0 1px 2px rgba(0, 0, 0, 0.3); }</c>
    /// —— 只写 popover 自己命中不了，漏掉 <c>&gt; arrow</c> 则会在带箭头的浮层上留下残留
    ///（箭头那圈线会跟着浮层一起出现）。
    /// </para>
    ///
    /// <para>
    /// <c>border-style: none</c> 是<b>必需</b>的那一条 ——
    /// 只把宽度写成 0 时，部分主题仍会按 style 保留边框占位（表现为内容被挤进来一点）。
    /// </para>
    /// </summary>
    const string BorderlessCss =
        "popover.mxui-popup-borderless, " +
        "popover.mxui-popup-borderless > contents, " +
        "popover.mxui-popup-borderless > arrow " +
        "{ border-style: none; border-width: 0; box-shadow: none; }";

    // display 级 provider。与透明底那个<b>分开存</b> —— 两者的生命周期独立，
    // 合成一个字段会让"只关描边"的调用把透明底一起摘掉（反之亦然）。
    CssProvider? _popoverBorderProvider;

    // 最近一次下发的描边显隐。留字段是为了重连时能补上 ——
    // 本能力不是依赖属性，没有"装配时自动重放一遍"的映射通道（见 Popup.SetBorderVisible 的注释），
    // 只能自己记着。初值 true = 不干预（主题原样），与"没调用过本能力"同义。
    bool _borderVisible = true;

    /// <summary>
    /// 挂上 / 摘下"浮层宿主无描边"。popover 由调用方传入而不是内部取 PlatformView ——
    /// 断开连接时基类已把 PlatformView 置空（与 WindowHandler.ApplyCss 同一条坑）。
    /// </summary>
    void ApplyPopoverBorderlessCss(Popover? popover, bool borderless)
    {
        if (popover is null) return;

        // 先摘：display 级 provider 不摘会跨 handler 复用残留（见字段注释）。
        if (_popoverBorderProvider is not null)
        {
            Gtk.StyleContext.RemoveProviderForDisplay(popover.GetDisplay(), _popoverBorderProvider);
            _popoverBorderProvider.Dispose();
            _popoverBorderProvider = null;
        }

        if (borderless)
        {
            popover.AddCssClass(BorderlessCssClass);

            var provider = Gtk.CssProvider.New();
            provider.LoadFromString(BorderlessCss);
            Gtk.StyleContext.AddProviderForDisplay(popover.GetDisplay(), provider,
                (uint)Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
            _popoverBorderProvider = provider;
        }
        else if (popover.HasCssClass(BorderlessCssClass))
        {
            popover.RemoveCssClass(BorderlessCssClass);
        }
    }

    /// <summary>
    /// <see cref="IPopupBorderSetter"/> 的 GTK4 落地：把宿主的描边清掉 / 交还主题。
    /// 本平台的 popover 确实自带描边，所以这里<b>不是</b>降级实现。
    /// </summary>
    void IPopupBorderSetter.SetPopupBorderVisible(bool visible)
    {
        _borderVisible = visible;
        RunNative(() => ApplyPopoverBorderlessCss(PlatformView?.View, !visible));
    }

    /// <summary>把浮层内容挂进原生 popover（与 WindowHandler.MapContent 同一职责）。</summary>
    static void MapChild(IPopupHandler handler, IPopup view)
    {
        if (GetPopover(handler) is not { } popover) return;
        if (GetWidget(view.Child?.Handler) is not { } widget) return;

        ((PopupHandler)handler).RunNative(() =>
        {
            if (!ReferenceEquals(GetWidget(view.Child?.Handler), widget)) return;
            if (!ReferenceEquals(popover.Child, widget)) popover.SetChild(widget);
            ApplyContentBackground(view);
        });
    }

    /// <summary>
    /// 把 Core 量出来的浮层尺寸落到内容控件上。
    ///
    /// <para>
    /// <b>为什么非它不可</b>：GTK4 的位置与尺寸都只能由<b>父容器</b>在
    /// <c>Layout.Allocate</c> 里给下来，而 <see cref="Popover"/> 不是
    /// <see cref="IGtkFrameHost"/> —— 它是原生控件，改不了也登记不进去。
    /// 于是内容控件的 <c>SetFrame</c> 走到
    /// <c>GtkFrameHosts.From(parent)?.SetChildFrame(...)</c> 时拿到 <c>null</c>，
    /// <b>整帧被静默丢弃</b>（与 Wasm 桥"div 不写 width/height 就是 0×0"同源的坏法）。
    /// 而 <see cref="Layout"/> 的 <c>Measure</c> 又写死返回 1 ——
    /// 两件事叠起来就是：popover 按 1×1 给自己定型，内容全落在裁剪区外，
    /// 用户看到"浮层确实弹出来了，但里面空无一物"。
    /// </para>
    ///
    /// <para>
    /// <b>为什么用 <c>SetContentSize</c> 而不是 <c>SetSizeRequest</c></b>：
    /// <see cref="Layout"/> 的大小完全由它自己的 <c>Measure</c> 决定，
    /// 尺寸请求会不会叠加到那上面<b>没有实测过</b>；而 <c>SetContentSize</c> 是
    /// 已经验过的那条通道（它把 minimum 与 natural 一起抬，见 <see cref="Layout"/> 的注释）。
    /// 只有内容不是面板宿主（比如直接放一个 <c>Button</c>）时才退回 <c>SetSizeRequest</c>。
    /// </para>
    ///
    /// <para>
    /// <b>只写尺寸、不写位置</b>：内容在浮层里的位置就是 (0,0)，
    /// 由 <see cref="Popover"/> 自己的 layout manager 给，不需要也不该由 Core 指定。
    /// </para>
    /// </summary>
    static void MapSetFrame(IPopupHandler handler, IPopup view, object? args)
    {
        if (args is not Rect frame) return;
        if (GetWidget(view.Child?.Handler) is not { } child) return;

        var w = Dpi.ToGtkSize(frame.Width, child, minimum: 0);
        var h = Dpi.ToGtkSize(frame.Height, child, minimum: 0);
        if (w <= 0 || h <= 0) return;

        ((PopupHandler)handler).RunNative(() =>
        {
            if (!ReferenceEquals(GetWidget(view.Child?.Handler), child)) return;
            if (Layout.From(child) is { } host) host.SetContentSize(w, h);
            else child.SetSizeRequest(w, h);
        });
    }

    static void MapOpen(IPopupHandler handler, IPopup view, object? args)
    {
        if (GetPopover(handler) is not { } popover) return;

        // Without an anchor, leave the popup closed. Only OnOpened acknowledges success.
        if (GetWidget(view.PlacementTarget?.Handler) is not { } anchor) return;

        var owner = (PopupHandler)handler;
        var serial = ++owner._openSerial; owner._openRequested = true;
        owner.RunNative(() =>
        {
            if (!owner._openRequested || owner._openSerial != serial) return;
            if (!ReferenceEquals(popover.GetParent(),anchor))
            {
                if (popover.GetParent() is not null)
                {
                    owner.UnbindPlacementSurface();
                    var closed = owner._onClosed;
                    if (closed is not null) popover.OnClosed -= closed;
                    try { popover.Unparent(); }
                    finally { if (closed is not null) popover.OnClosed += closed; }
                }
                popover.SetParent(anchor);
            }
            // Changing autohide on a mapped GTK4 popover unrealizes it. Core
            // owns drawing popup families, so their native policy stays fixed.
            popover.SetAutohide(view is not IPopupDrawingSurface && !view.StaysOpen);
            popover.SetHasArrow(view.HasArrow);
            var horizontalOffset = view.HorizontalOffset;
            var verticalOffset = view.VerticalOffset;
            if (view is IPopupAnchorBounds { AnchorBounds: Rect bounds })
            {
                popover.SetPointingTo(new Gdk.Rectangle
                {
                    X = Dpi.ToGtkOffset(bounds.X,anchor), Y = Dpi.ToGtkOffset(bounds.Y,anchor),
                    Width = Math.Max(1,Dpi.ToGtkOffset(bounds.Width,anchor)), Height = Math.Max(1,Dpi.ToGtkOffset(bounds.Height,anchor))
                });
                if (view is IPopupDrawingSurface)
                {
                    // Drawing offsets start at an edge. GtkPopover centers along that edge.
                    if (view.Placement is PopupPlacement.Top or PopupPlacement.Bottom)
                        horizontalOffset += (view.Width - bounds.Width) / 2;
                    else if (view.Placement is PopupPlacement.Left or PopupPlacement.Right)
                        verticalOffset += (view.Height - bounds.Height) / 2;
                }
            }
            popover.SetPosition(ToPositionType(view.Placement));
            popover.SetOffset(Dpi.ToGtkOffset(horizontalOffset, anchor),
                Dpi.ToGtkOffset(verticalOffset, anchor));

            if (!popover.GetVisible()) popover.Popup();
            owner.BindPlacementSurface();
        });
        view.OnOpened(EventArgs.Empty);
    }

    static void MapClose(IPopupHandler handler, IPopup view, object? args)
    {
        // Drawing surfaces acknowledge retirement now; their native widget may
        // only be hidden/released after the snapshot callback returns.
        if(GetPopover(handler) is not { } popover)return;
        var owner = (PopupHandler)handler;
        var serial = ++owner._openSerial; owner._openRequested = false;
        owner.RunNative(() =>
        {
            if (owner._openRequested || owner._openSerial != serial) return;
            if(view is IPopupDrawingSurface)
            { popover.SetAutohide(false); popover.Popdown(); popover.SetVisible(false); }
            else popover.Popdown();
        });
        if(view is IPopupDrawingSurface) view.OnClosed(EventArgs.Empty);
    }

    static void MapIsPopupSupported(IPopupHandler handler, IPopup view, object? args)
    {
        if (args is not PopupSupportRequest request) return;
        request.TrySetResult(true);
    }

    /// <summary>
    /// 把契约的放置档位翻译成 GTK4 的 <c>PositionType</c>。
    /// GTK4 只有四条边，<see cref="PopupPlacement.Relative"/> 与
    /// <see cref="PopupPlacement.Center"/> 没有对应物，降级为 <c>Bottom</c>（见类型注释）。
    /// </summary>
    static PositionType ToPositionType(PopupPlacement placement) => placement switch
    {
        PopupPlacement.Top => PositionType.Top,
        PopupPlacement.Left => PositionType.Left,
        PopupPlacement.Right => PositionType.Right,
        _ => PositionType.Bottom,
    };
}
