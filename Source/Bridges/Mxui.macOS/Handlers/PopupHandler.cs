using AppKit;
using CoreGraphics;
using Foundation;
using IPopupHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPopup, MicroSugar.Mxui.PlatformView<AppKit.NSPopover>>;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// Core <see cref="IPopup"/> 的 AppKit 落地：原生 <c>NSPopover</c>。
///
/// <para>
/// <b>为什么是 <c>NSPopover</c> 而不是 <c>NSMenu</c> / 自绘 <c>NSWindow</c></b>：
/// <c>NSMenu</c> 只吃 <c>NSMenuItem</c>，塞不进任意内容，而本契约的
/// <see cref="IPopup.Child"/> 是<b>任意视图树</b>（样例里就是"边框 + 四个按钮"）。
/// 自绘无边框 <c>NSWindow</c> 能做到，但轻量关闭、翻转、箭头、动画全要自己实现 ——
/// 那正是 <c>NSPopover</c> 已经做好的部分。
/// </para>
///
/// <para>
/// <b>轻量关闭</b>：走 <c>Behavior</c> 而不是自己装事件监听。
/// <list type="bullet">
/// <item><see cref="IPopup.StaysOpen"/> = <c>false</c>（默认）→
///   <c>NSPopoverBehavior.Transient</c>：点击浮层之外即关，这是 AppKit 的原生语义。</item>
/// <item><see cref="IPopup.StaysOpen"/> = <c>true</c> →
///   <c>NSPopoverBehavior.ApplicationDefined</c>：只有代码显式关才关。</item>
/// </list>
/// 注意 <c>Transient</c> 与 WinUI 的 <c>IsLightDismissEnabled</c> 不是同一个力度：
/// AppKit 的 Transient 会在<b>点击本应用其它窗口</b>时也关掉浮层，
/// 这是平台固有行为，本桥不额外干预。
/// </para>
///
/// <para>
/// <b>关闭必须回报</b>：<c>NSPopoverDelegate.DidClose</c> —— 轻量关闭这条路上
/// Core 不会收到任何通知，不回报 <see cref="IPopup.OnClosed"/> 的话
/// <see cref="IPopup.IsOpen"/> 会一直停在 <c>true</c>，浮层<b>第二次就打不开</b>
/// （见 <see cref="IPopup"/> 契约注释）。
/// </para>
///
/// <para>
/// <b>本平台对契约的兑现程度</b>：
/// <list type="bullet">
/// <item>四条边（Bottom/Top/Left/Right）→ <c>NSRectEdge</c>，<b>完全支持</b>。</item>
/// <item><see cref="PopupPlacement.Center"/> / <see cref="PopupPlacement.Relative"/> →
///   <b>不支持</b>，降级为 <see cref="PopupPlacement.Bottom"/>（<c>NSPopover</c> 同样只认四条边）。</item>
/// <item><see cref="IPopup.StaysOpen"/> → <c>Behavior</c>，<b>完全支持</b>。</item>
/// <item><see cref="IPopup.HasArrow"/> → <b>本平台不读</b>：<c>NSPopover</c> 的箭头是外观的
///   固有组成部分，<b>没有公开的开关</b>（要去掉只能走私有 API 或自绘）。按契约
///   "缺键不映射"静默忽略。</item>
/// <item><see cref="IPopup.FlipOnOverflow"/> → <b>本平台不读</b>：<c>NSPopover</c> 放不下时
///   <b>总是</b>自行翻边（<c>preferredEdge</c> 只是"偏好"），没有关掉这个能力的开关。</item>
/// <item><see cref="IPopup.HorizontalOffset"/> / <see cref="IPopup.VerticalOffset"/> →
///   通过平移 <c>positioningRect</c> 实现，见 <see cref="ToPositioningRect"/> 的注释
///   （AppKit 没有独立的 offset 属性）。</item>
/// </list>
/// </para>
///
/// <para>
/// ⚠️ <b>未真机验证</b>：本机没有 Mac，这里只有"绑定里这些成员存在"这一条依据。
/// 特别地，<b>锚点视图 <c>IsFlipped</c> 时 <c>NSRectEdge</c> 的方向是否仍如字面</b>
/// 这一条没有实证 —— 若真机发现"下方"跑到了上面，改 <see cref="ToEdge"/> 一处即可。
/// </para>
/// </summary>
public class PopupHandler : ViewHandler<IPopup, PlatformView<NSPopover>>, IPopupHandler, IBackgroundSetter
{
    NSObject? _placementMove, _placementSize;
    NSWindow? _placementWindow;
    private void UnbindPlacementWindow()
    {
        if (_placementMove is not null) { NSNotificationCenter.DefaultCenter.RemoveObserver(_placementMove); _placementMove.Dispose(); }
        if (_placementSize is not null) { NSNotificationCenter.DefaultCenter.RemoveObserver(_placementSize); _placementSize.Dispose(); }
        _placementMove=null; _placementSize=null; _placementWindow=null;
    }
    private void BindPlacementWindow()
    {
        var window=GetPopover(this)?.ContentViewController?.View.Window;
        if (VirtualView is IPopupPlacementFeedback && window is not null && !ReferenceEquals(window,_placementWindow))
        {
            UnbindPlacementWindow(); _placementWindow=window;
            _placementMove=NSNotificationCenter.DefaultCenter.AddObserver(NSWindow.DidMoveNotification,_=>ReportPlacement(),window);
            _placementSize=NSNotificationCenter.DefaultCenter.AddObserver(NSWindow.DidResizeNotification,_=>ReportPlacement(),window);
        }
        ReportPlacement();
    }
    private void ReportPlacement()
    {
        if (VirtualView is IPopup view) ReportContentPlacement(view);
    }
    internal static void ReportContentPlacement(IPopup view)
    {
        if (!view.IsOpen || view is not IPopupPlacementFeedback ||
            GetView(view.Child?.Handler) is not { Window: { } contentWindow } child ||
            GetView(view.PlacementTarget?.Handler) is not { Window: { } anchorWindow } anchor) return;
        var screen=contentWindow.ConvertRectToScreen(child.ConvertRectToView(child.Bounds,null));
        var b=anchor.ConvertRectFromView(anchorWindow.ConvertRectFromScreen(screen),null);
        var y=anchor.IsFlipped ? b.Y-anchor.Bounds.Y : anchor.Bounds.GetMaxY()-b.GetMaxY();
        PopupPlacementFeedback.Report(view,new Rect((double)(b.X-anchor.Bounds.X),(double)y,(double)b.Width,(double)b.Height));
    }
    // 委托由 Handler 持有 —— NSPopover.Delegate 是弱引用，不自己留住就会被 GC 掉，
    // 于是"浮层关了但没回报"这种最难查的症状。存成字段还为了 Disconnect 时能精确摘掉。
    NSPopoverDelegate? _delegate;
    NSRectEdge? _openEdge;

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
    };

    protected override PlatformView<NSPopover> CreatePlatformElement()
    {
        var popover = new NSPopover();
        return new PlatformView<NSPopover>(popover, popover.Handle, popover.Dispose);
    }

    private AppleApplicationAppearance? _appearance;

    protected override void ConnectHandler(IPopup virtualView, PlatformView<NSPopover> platformView)
    {
        // 关闭必须回报给 Core —— 否则 IPopup.IsOpen 一直停在 true，
        // 下一次 Open() 被"幂等"挡住，浮层从此再也打不开。
        // ⚠️ `PlatformView<T>.View` 声明为 `T?`（`base.View as T`），解引用前必须守卫 ——
        // 本仓八个桥一律写 `if (platformView.View is { } x)`，直接 `.View.` 在 Debug 下是 CS8602 错误。
        if (platformView.View is not { } popover) return;

        _appearance = new AppleApplicationAppearance(dark => popover.Appearance = WindowHandler.AppearanceFor(dark));
        _delegate = new CloseReporter(() => { UnbindPlacementWindow(); virtualView.OnClosed(EventArgs.Empty); },BindPlacementWindow);
        popover.Delegate = _delegate;
    }

    protected override void DisconnectHandler(IPopup virtualView, PlatformView<NSPopover> platformView)
    {
        _appearance?.Dispose();
        _appearance = null;
        // 先摘字段、再解引用原生控件：即使此刻取不到控件，委托字段也必须清掉 ——
        // 否则 handler 被复用到下一个视图时还挂着上一轮的 lambda。
        var del = _delegate;
        _delegate = null;
        UnbindPlacementWindow();

        if (platformView.View is not { } popover) return;

        // 绑定把 Delegate 声明成不可空，但置空在 ObjC 侧是合法且必要的 ——
        // 不置空的话 popover 被复用时会继续往已被丢弃的旧委托上报。
        if (del is not null) popover.Delegate = null!;

        popover.Close();
    }

    static NSPopover? GetPopover(IPopupHandler? handler) => handler?.PlatformView?.View;

    static NSView? GetView(IViewHandler? handler) => handler?.PlatformView?.View as NSView;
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
    void IBackgroundSetter.SetBackground(MicroSugar.Mxui.Media.Brush? brush)
        => ApplyContentBackground(VirtualView as IPopup);

    static void ApplyContentBackground(IPopup? view)
    {
        if (view is null) return;
        if (view.Child?.Handler is IBackgroundSetter setter) setter.SetBackground(view.Background);
    }

    /// <summary>
    /// 把浮层内容挂进原生 popover。
    /// <c>NSPopover</c> 只收 <c>NSViewController</c>（不收裸 <c>NSView</c>），
    /// 所以这里包一层空的视图控制器 —— 与 iOS 侧
    /// <c>UIPopoverPresentationController</c> 的处境一致。
    /// </summary>
    static void MapChild(IPopupHandler handler, IPopup view)
    {
        if (GetPopover(handler) is not { } popover) return;
        if (GetView(view.Child?.Handler) is not { } content) return;

        if (ReferenceEquals(popover.ContentViewController?.View, content)) return;

        var controller = new NSViewController();
        controller.View = content;
        popover.ContentViewController = controller;

        // 内容换了（或首次挂上），把浮层的背景补交给新的内容根。
        // 必须补这一下：Background 可能**早于** Child 被设（全局 ViewMapper 的键
        // 排在 PopupMapper 自己的键之前），那一刻内容根还不存在，值会被丢掉。
        ApplyContentBackground(view);
    }

    static void MapOpen(IPopupHandler handler, IPopup view, object? args)
    {
        if (GetPopover(handler) is not { } popover) return;

        // Without an anchor, leave the popup closed. Only OnOpened acknowledges success.
        if (GetView(view.PlacementTarget?.Handler) is not { } anchor) return;

        // 内容尺寸。AppKit 用 <c>ContentSize</c> 定浮层大小，不会自动跟着
        // 内容视图的 Frame 走 —— Core 已经量过一次（父容器为空时 Popup 自己
        // PerformLayout，见 View.InvalidateMeasure），所以这里能读到真实尺寸。
        // 读不到（0）时不硬写：让 AppKit 用内容视图自己的 Frame，总比写死 0 好。
        if (GetView(view.Child?.Handler) is { } content)
        {
            var size = content.Frame.Size;
            if (size.Width > 0 && size.Height > 0) popover.ContentSize = size;
        }

        popover.Behavior = view.StaysOpen
            ? NSPopoverBehavior.ApplicationDefined
            : NSPopoverBehavior.Transient;

        var edge = ToEdge(view.Placement);
        var self = (PopupHandler)handler;
        if (popover.Shown && self._openEdge == edge) popover.PositioningRect = ToPositioningRect(anchor, view);
        else popover.Show(ToPositioningRect(anchor, view), anchor, edge);
        self._openEdge = edge;
        view.OnOpened(EventArgs.Empty);
        self.BindPlacementWindow();
    }

    static void MapClose(IPopupHandler handler, IPopup view, object? args)
    {
        // Close 会触发 Delegate.DidClose → 回到 OnClosed，Core 的状态由那条路径清。
        // 这里不再手动调一次，避免 Closed 被发两遍。
        GetPopover(handler)?.Close();
    }

    static void MapIsPopupSupported(IPopupHandler handler, IPopup view, object? args)
    {
        if (args is not PopupSupportRequest request) return;
        request.TrySetResult(true);
    }

    /// <summary>
    /// 把契约的偏移折叠进 <c>positioningRect</c>。
    ///
    /// <para>
    /// <b>为什么这么绕</b>：AppKit 没有 <c>VerticalOffset</c> 这种属性，浮层位置完全由
    /// <c>positioningRect</c>（锚点视图坐标系里的一个矩形）决定 —— 平移它等于平移浮层。
    /// </para>
    ///
    /// <para>
    /// <b>为什么 Y 要看 <c>IsFlipped</c></b>：契约里的偏移是<b>屏幕轴向</b>
    /// （x 正向右、y 正向下，与 GTK / WinForms / Wasm 三桥一致），而
    /// <c>positioningRect</c> 用的是锚点视图<b>自己的</b>坐标系。本桥的容器
    /// （<c>MxuiContainerView</c>）是 flipped（左上原点），而 <c>NSButton</c>
    /// 这类系统控件不是（左下原点、Y 向上）—— 不换算的话同一份偏移在两类锚点上
    /// 会朝相反方向走。
    /// </para>
    /// </summary>
    static CGRect ToPositioningRect(NSView anchor, IPopup view)
    {
        var bounds = anchor.Bounds;
        if (view is IPopupAnchorBounds { AnchorBounds: Rect part })
        {
            var top = part.Y+view.VerticalOffset;
            return new CGRect((nfloat)(part.X+view.HorizontalOffset),
                anchor.IsFlipped ? (nfloat)top : bounds.Height-(nfloat)(top+part.Height),
                (nfloat)part.Width,(nfloat)part.Height);
        }
        nfloat y = anchor.IsFlipped
            ? (nfloat)view.VerticalOffset
            : -(nfloat)view.VerticalOffset;
        return new CGRect((nfloat)view.HorizontalOffset, y, bounds.Width, bounds.Height);
    }

    /// <summary>
    /// 把契约的放置档位翻译成 <c>NSRectEdge</c>。
    ///
    /// <para>
    /// 语义是"浮层贴在锚点的哪条边上"：<c>MinY</c> = 贴在锚点下沿（浮层在下方），
    /// <c>MaxY</c> = 上沿，<c>MinX</c> = 左沿，<c>MaxX</c> = 右沿。
    /// 降级策略与 GTK / GTK4 / WinUI 同源：只认四条边，其余落 <c>Bottom</c>。
    /// </para>
    /// </summary>
    static NSRectEdge ToEdge(PopupPlacement placement) => placement switch
    {
        PopupPlacement.Top => NSRectEdge.MaxYEdge,
        PopupPlacement.Left => NSRectEdge.MinXEdge,
        PopupPlacement.Right => NSRectEdge.MaxXEdge,
        _ => NSRectEdge.MinYEdge,
    };

    /// <summary>
    /// <c>NSPopoverDelegate</c> 的实现：只接 <c>DidClose</c> 一条。
    ///
    /// <para>
    /// 为什么用子类而不是事件：<c>NSPopoverDelegate</c> 是<b>类</b>不是接口，
    /// 而 <c>NSPopover.Delegate</c> 是<b>弱引用</b> —— 不额外持有就会被回收。
    /// <see cref="PopupHandler._delegate"/> 那个字段就是为此存在的。
    /// </para>
    /// </summary>
    sealed class CloseReporter : NSPopoverDelegate
    {
        readonly Action _onClosed;
        readonly Action _onShown;

        public CloseReporter(Action onClosed,Action onShown) { _onClosed = onClosed; _onShown=onShown; }

        public override void DidClose(NSNotification notification) => _onClosed();
        public override void DidShow(NSNotification notification) => _onShown();
    }
}
