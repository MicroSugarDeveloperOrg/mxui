using CoreFoundation;
using CoreGraphics;
using Foundation;
using UIKit;
using UView = UIKit.UIView;
using IPopupHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPopup, MicroSugar.Mxui.PlatformView<UIKit.UIViewController>>;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// Core <see cref="IPopup"/> 的 UIKit 落地：<c>UIPopoverPresentationController</c>。
///
/// <para>
/// <b>为什么不是"一个裸 <c>UIView</c> 浮在窗口上"</b>：iOS 上浮层的原生形态就是
/// "以 <c>UIModalPresentationStyle.Popover</c> 呈现一个 <c>UIViewController</c>"。
/// 系统在这一条路上免费提供了：轻量关闭（点外部）、翻转、指向锚点的箭头、
/// 以及在"紧凑宽度"（iPhone 竖屏）下<b>自动降级成全屏 sheet</b> ——
/// 最后一条尤其重要：竖屏 iPhone 上本来就没有"挂在按钮旁边的小浮层"这个形态，
/// 系统自动降级是 Apple HIG 认可的做法，自绘 <c>UIView</c> 只能自己重造这一整套。
/// </para>
///
/// <para>
/// <b>轻量关闭</b>：走 <c>ModalInPresentation</c>（iOS 13+），而不是自己装手势。
/// <list type="bullet">
/// <item><see cref="IPopup.StaysOpen"/> = <c>false</c>（默认）→ <c>false</c>：
///   点浮层之外即关，这是 iOS 呈现式浮层的默认语义。</item>
/// <item><see cref="IPopup.StaysOpen"/> = <c>true</c> → <c>true</c>：
///   系统不再自动关闭，只有代码显式 <c>Dismiss</c> 才关。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>关闭必须回报</b>：<c>UIPopoverPresentationControllerDelegate.DidDismissPopover</c> ——
/// 轻量关闭这条路上 Core 不会收到任何通知，不回报 <see cref="IPopup.OnClosed"/> 的话
/// <see cref="IPopup.IsOpen"/> 会一直停在 <c>true</c>，浮层<b>第二次就打不开</b>
/// （见 <see cref="IPopup"/> 契约注释）。
/// </para>
///
/// <para>
/// <b>本平台对契约的兑现程度</b>：
/// <list type="bullet">
/// <item>四条边（Bottom/Top/Left/Right）→ <c>PermittedArrowDirections</c>，<b>完全支持</b>。</item>
/// <item><see cref="PopupPlacement.Center"/> / <see cref="PopupPlacement.Relative"/> →
///   <b>不支持</b>，降级为 <see cref="PopupPlacement.Bottom"/>（与其它七桥同源）。</item>
/// <item><see cref="IPopup.StaysOpen"/> → <c>ModalInPresentation</c>，<b>完全支持</b>。</item>
/// <item><see cref="IPopup.HasArrow"/> → 由 <c>PermittedArrowDirections</c> 表达：
///   <c>false</c> 时传 <c>UIPopoverArrowDirection.Unknown</c>（原始值 0）去掉箭头 ——
///   这是社区通行做法，但 Apple 未把它写成正式约定，且已知会连带影响呈现动画。
///   ⚠️ <b>未真机验证</b>，若观感不可接受，把 <see cref="ToArrowDirection"/> 里
///   <c>HasArrow</c> 那个分支去掉即回到"总是有箭头"。</item>
/// <item><see cref="IPopup.FlipOnOverflow"/> → <b>本平台不读</b>：本桥按档位只给一个方向，
///   放不下时系统自行处理（通常会挪动或缩窄），没有开关能关掉这个行为。</item>
/// <item><see cref="IPopup.HorizontalOffset"/> / <see cref="IPopup.VerticalOffset"/> →
///   平移 <c>SourceRect</c> 实现，见 <see cref="ToSourceRect"/> 的注释
///   （UIKit 没有独立的 offset 属性）。</item>
/// </list>
/// </para>
///
/// <para>
/// ⚠️ <b>未真机验证</b>：本机没有 Mac / iOS 设备，这里只有"绑定里这些成员存在"
/// 这一条依据。<see cref="FindPresentingController"/> 那条响应链查找尤其需要实机确认。
/// </para>
/// </summary>
public class PopupHandler : ViewHandler<IPopup, PlatformView<UIViewController>>, IPopupHandler, IBackgroundSetter
{
    private UIEdgeInsets? _defaultPopoverMargins;
    private sealed class PlacementController : UIViewController
    {
        internal Action? GeometryChanged;
        internal bool IsAppearing { get; private set; }
        private bool _presenting, _closing, _release;
        private Action? _closed, _reopen;
        private int _generation;

        internal bool DeferOpen(Action open)
        {
            if (!_closing) return false;
            _reopen = open;
            return true;
        }

        internal void Present(UIViewController presenter, IPopup popup, PopupHandler handler,
            UIPopoverPresentationController presentation)
        {
            if (_closed is not null || _release) return;
            var generation = ++_generation;
            _closed = () => popup.OnClosed(EventArgs.Empty);
            void Dismissed() => Finish(generation);
            // UIKit can allocate a new presentation controller on every open.
            handler._reporter = popup is IPopupDrawingSurface
                ? new DrawingPopoverCloseReporter(Dismissed)
                : new PopoverCloseReporter(Dismissed);
            presentation.Delegate = handler._reporter;
            _presenting = true;
            presenter.PresentViewController(this, true, () =>
            {
                if (generation != _generation || _closed is null) return;
                _presenting = false;
                if (_closing) DismissPresented(generation, popup is IPopupDrawingSurface);
            });
            if (PresentingViewController is null)
            {
                Finish(generation);
                return;
            }
            popup.OnOpened(EventArgs.Empty);
        }

        internal void RequestClose(bool drawing)
        {
            _reopen = null;
            if (_closing || _closed is null) return;
            _closing = true;
            // UIKit ignores a dismissal during presentation. Wait for its completion.
            if (!_presenting) DismissPresented(_generation, drawing);
        }

        private void DismissPresented(int generation, bool drawing)
        {
            void Dismiss()
            {
                if (generation != _generation || _closed is null) return;
                if (PresentingViewController is not { } presenter ||
                    presenter.PresentedViewController?.Handle != Handle)
                {
                    Finish(generation);
                    return;
                }
                // A programmatic dismissal does not call DidDismissPopover.
                presenter.DismissViewController(!drawing && !_release, () => Finish(generation));
            }

            // Drawing may be tearing down its surface inside a UIKit callback.
            if (drawing) DispatchQueue.MainQueue.DispatchAsync(Dismiss);
            else Dismiss();
        }

        private void Finish(int generation)
        {
            if (generation != _generation || _closed is not { } notify) return;
            var reopen = _reopen;
            _closed = _reopen = null;
            _presenting = _closing = false;
            try { notify(); }
            finally { if (_release && Handle != IntPtr.Zero) Dispose(); }
            if (!_release && generation == _generation) reopen?.Invoke();
        }

        internal void ReleaseController()
        {
            _release = true;
            _reopen = null;
            if (_closed is null) Dispose();
        }

        public override void ViewDidLayoutSubviews() { base.ViewDidLayoutSubviews(); GeometryChanged?.Invoke(); }
        public override void ViewWillAppear(bool animated)
        {
            IsAppearing = true;
            base.ViewWillAppear(animated);
        }
        public override void ViewDidAppear(bool animated)
        {
            base.ViewDidAppear(animated);
            IsAppearing = false;
            ViewIfLoaded?.SetNeedsLayout();
            GeometryChanged?.Invoke();
        }
    }

    internal static bool IsContentAppearing(UView view)
        => view.NextResponder is PlacementController { IsAppearing: true };
    private void ReportPlacement()
    {
        if (VirtualView is not IPopup { IsOpen:true } view || view is not IPopupPlacementFeedback ||
            GetView(view.Child?.Handler) is not { Window:not null } child || GetView(view.PlacementTarget?.Handler) is not { Window:not null } anchor) return;
        var b=child.ConvertRectToView(child.Bounds,anchor);
        PopupPlacement? side=GetController(this)?.PopoverPresentationController?.ArrowDirection switch
        { UIPopoverArrowDirection.Up => PopupPlacement.Bottom, UIPopoverArrowDirection.Down => PopupPlacement.Top,
          UIPopoverArrowDirection.Left => PopupPlacement.Right, UIPopoverArrowDirection.Right => PopupPlacement.Left, _ => null };
        PopupPlacementFeedback.Report(view,new Rect((double)b.X,(double)b.Y,(double)b.Width,(double)b.Height),side);
    }
    // 委托由 Handler 持有 —— PresentationController.Delegate 在 ObjC 侧是 weak，
    // 不自己留住就会被 GC 掉，于是"浮层关了但没回报"这种最难查的症状。
    PopoverCloseReporter? _reporter;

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

    protected override PlatformView<UIViewController> CreatePlatformElement()
    {
        var controller = new PlacementController();

        // 必须在**取** PopoverPresentationController 之前设好呈现样式 ——
        // 这个属性只有在 ModalPresentationStyle == Popover 时才非 null。
        controller.ModalPresentationStyle = UIModalPresentationStyle.Popover;

        return new PlatformView<UIViewController>(controller, controller.Handle.Handle, controller.ReleaseController);
    }

    private AppleApplicationAppearance? _appearance;

    protected override void ConnectHandler(IPopup virtualView, PlatformView<UIViewController> platformView)
    {
        // 关闭必须回报给 Core —— 否则 IPopup.IsOpen 一直停在 true，
        // 下一次 Open() 被"幂等"挡住，浮层从此再也打不开。
        // ⚠️ `PlatformView<T>.View` 声明为 `T?`（`base.View as T`），解引用前必须守卫 ——
        // 本仓八个桥一律写 `if (platformView.View is { } x)`，直接 `.View.` 在 Debug 下是 CS8602 错误。
        if (platformView.View is not { } controller) return;
        _appearance = new AppleApplicationAppearance(dark =>
        {
            controller.OverrideUserInterfaceStyle = SafeAreaContentHost.StyleFor(dark);
            if (virtualView.Background is null) ApplyContentBackground(virtualView);
        });
        if (controller is PlacementController placement) placement.GeometryChanged=ReportPlacement;
    }

    protected override void DisconnectHandler(IPopup virtualView, PlatformView<UIViewController> platformView)
    {
        _appearance?.Dispose();
        _appearance = null;
        // 先摘字段、再解引用原生控件：即使此刻取不到控件，委托字段也必须清掉 ——
        // 否则 handler 被复用到下一个视图时还挂着上一轮的 lambda。
        var reporter = _reporter;
        _reporter = null;
        if (platformView.View is PlacementController placement) placement.GeometryChanged=null;

        if (platformView.View is not { } controller) return;

        if (reporter is not null && controller.PopoverPresentationController is { } presentation)
            presentation.Delegate = null;

        if (controller is PlacementController active) active.RequestClose(virtualView is IPopupDrawingSurface);
    }

    static UIViewController? GetController(IPopupHandler? handler) => handler?.PlatformView?.View;

    static UView? GetView(IViewHandler? handler) => handler?.PlatformView?.View as UView;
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
        var brush = view.Background ?? (view.Child as IView)?.Background;
        if (view.Child?.Handler is IBackgroundSetter setter) setter.SetBackground(brush);

        // On iPhone the popover adapts to a sheet. Its backing surface belongs to
        // the presenter, so transparent content could put white text on white.
        if (brush is null && view is not IPopupDrawingSurface &&
            AppleApplicationAppearance.RequestedDark.HasValue && GetView(view.Child?.Handler) is { } child)
            child.BackgroundColor = UIColor.SystemBackground;
    }

    /// <summary>
    /// 把浮层内容挂进被呈现的视图控制器。
    /// iOS 与 macOS 同款处境：系统只收 <c>UIViewController</c>，不收裸 <c>UIView</c>。
    /// </summary>
    static void MapChild(IPopupHandler handler, IPopup view)
    {
        if (GetController(handler) is not { } controller) return;
        if (GetView(view.Child?.Handler) is not { } content) return;

        if (ReferenceEquals(controller.View, content)) return;
        controller.View = content;

        // 内容换了（或首次挂上），把浮层的背景补交给新的内容根。
        // 必须补这一下：Background 可能**早于** Child 被设（全局 ViewMapper 的键
        // 排在 PopupMapper 自己的键之前），那一刻内容根还不存在，值会被丢掉。
        ApplyContentBackground(view);
    }

    static void MapOpen(IPopupHandler handler, IPopup view, object? args)
    {
        if (GetController(handler) is not PlacementController controller) return;
        if (controller.DeferOpen(() => MapOpen(handler, view, args))) return;

        // Without an anchor, leave the popup closed. Only OnOpened acknowledges success.
        if (GetView(view.PlacementTarget?.Handler) is not { } anchor) return;

        // 呈现方。Present 必须从某个已在界面上的 UIViewController 发起 ——
        // 找不到就退到"不打开"，理由同上。
        if (FindPresentingController(anchor) is not { } presenter) return;

        // 内容尺寸。UIKit 用 PreferredContentSize 定浮层大小，不会自动跟着
        // 内容视图的 Frame 走 —— Core 已经量过一次（父容器为空时 Popup 自己
        // PerformLayout，见 View.InvalidateMeasure），所以这里能读到真实尺寸。
        if (GetView(view.Child?.Handler) is { } content)
        {
            var size = content.Frame.Size;
            if (size.Width > 0 && size.Height > 0) controller.PreferredContentSize = size;
        }

        // StaysOpen = true 时系统不再自动关闭（iOS 13+）。
        controller.ModalInPresentation = view.StaysOpen;

        if (controller.PopoverPresentationController is not { } presentation) return;

        presentation.SourceView = anchor;
        presentation.SourceRect = ToSourceRect(anchor, view);
        presentation.PermittedArrowDirections = ToArrowDirection(view.Placement, view.HasArrow);
        var self = (PopupHandler)handler;
        var defaultMargins = self._defaultPopoverMargins ??= presentation.PopoverLayoutMargins;
        if (view is IPopupPlacementRegion { PlacementRegion: Rect region } && anchor.Window is { } window)
        {
            var area = anchor.ConvertRectToView(new CGRect(region.X, region.Y, region.Width, region.Height), window);
            var bounds = window.Bounds;
            var bottom = GetPopoverLayoutBottom(view, area, bounds);
            // UIKit already excludes the horizontal safe-area insets in its popover layout.
            var safeArea = window.SafeAreaInsets;
            presentation.PopoverLayoutMargins = new UIEdgeInsets(
                (nfloat)Math.Max((double)defaultMargins.Top, area.Y - bounds.Y),
                (nfloat)Math.Max((double)defaultMargins.Left, area.X - bounds.X - safeArea.Left),
                (nfloat)Math.Max((double)defaultMargins.Bottom, bottom - (double)area.GetMaxY()),
                (nfloat)Math.Max((double)defaultMargins.Right, bounds.GetMaxX() - area.GetMaxX() - safeArea.Right));
        }
        else presentation.PopoverLayoutMargins = defaultMargins;
        if (view is IPopupDrawingSurface {IsEnableTransparent:true}) presentation.BackgroundColor=UIColor.Clear;

        controller.Present(presenter, view, self, presentation);
        ((PopupHandler)handler).ReportPlacement();
    }

    static double GetPopoverLayoutBottom(IPopup popup, CGRect area, CGRect windowBounds)
    {
        var bottom = (double)windowBounds.GetMaxY();
        for (var target = popup.PlacementTarget; target is not null; target = target.Parent)
        {
            if (target is not IWindow owner) continue;
            var environment = owner.GetWindowEnvironment().Current;
            // UIKit already shrinks its popover layout for a docked keyboard.
            // Keep any extra restriction from the drawing viewport or fold.
            if (environment is { IsInputPaneVisible: true, InputPaneOcclusion: { IsEmpty: false } keyboard } &&
                keyboard.Bottom >= bottom && keyboard.Left <= (double)area.X && keyboard.Right >= (double)area.GetMaxX())
                return keyboard.Top;
            break;
        }
        return bottom;
    }

    static void MapClose(IPopupHandler handler, IPopup view, object? args)
    {
        if (GetController(handler) is PlacementController controller)
            controller.RequestClose(view is IPopupDrawingSurface);
    }

    static void MapIsPopupSupported(IPopupHandler handler, IPopup view, object? args)
    {
        if (args is not PopupSupportRequest request) return;
        request.TrySetResult(true);
    }

    /// <summary>
    /// 把契约的偏移折叠进 <c>SourceRect</c>。
    ///
    /// <para>
    /// <b>为什么这么绕</b>：UIKit 没有 <c>VerticalOffset</c> 这种属性，浮层位置完全由
    /// <c>SourceRect</c>（锚点视图坐标系里的一个矩形）决定 —— 平移它等于平移浮层。
    /// </para>
    ///
    /// <para>
    /// <b>不用像 macOS 那样判 <c>IsFlipped</c></b>：UIKit 的视图几何<b>一律</b>是
    /// 左上原点、Y 向下（与 AppKit 相反），所以契约里"y 正向下"可以直接用。
    /// </para>
    /// </summary>
    static CGRect ToSourceRect(UView anchor, IPopup view)
    {
        var bounds = anchor.Bounds;
        if (view is IPopupAnchorBounds { AnchorBounds: Rect part })
            return new CGRect((nfloat)(part.X+view.HorizontalOffset),(nfloat)(part.Y+view.VerticalOffset),(nfloat)part.Width,(nfloat)part.Height);
        return new CGRect((nfloat)view.HorizontalOffset, (nfloat)view.VerticalOffset,
                          bounds.Width, bounds.Height);
    }

    /// <summary>
    /// 把契约的放置档位翻译成 <c>UIPopoverArrowDirection</c>。
    ///
    /// <para>
    /// ⚠️ <b>这个枚举说的是"箭头指向哪边"，不是"浮层在锚点哪边"</b> —— 两者刚好相反：
    /// 浮层在锚点<b>下方</b>时，箭头从浮层往上指，所以是 <c>Up</c>。
    /// 弄反了的症状是"浮层跑到了对面"，而且因为有箭头看着像"位置算错了"，很难查。
    /// </para>
    ///
    /// <para>
    /// <see cref="IPopup.HasArrow"/> 为 <c>false</c> 时传 <c>Unknown</c>（原始值 0）
    /// 去掉箭头 —— 社区通行做法，但 Apple 未正式约定，详见类型注释。
    /// </para>
    /// </summary>
    static UIPopoverArrowDirection ToArrowDirection(PopupPlacement placement, bool hasArrow)
    {
        if (!hasArrow) return UIPopoverArrowDirection.Unknown;

        return placement switch
        {
            PopupPlacement.Top => UIPopoverArrowDirection.Down,
            PopupPlacement.Left => UIPopoverArrowDirection.Right,
            PopupPlacement.Right => UIPopoverArrowDirection.Left,
            _ => UIPopoverArrowDirection.Up,
        };
    }

    /// <summary>
    /// 找出能发起 <c>Present</c> 的那个 <c>UIViewController</c>。
    ///
    /// <para>
    /// <b>为什么要"找"</b>：契约只给了锚点<b>视图</b>（<see cref="IPopup.PlacementTarget"/>），
    /// 而 <c>PresentViewController</c> 必须由视图<b>控制器</b>发起。UIKit <b>没有</b>
    /// "由 view 反查它所属 viewController"的公开 API —— 沿 <c>NextResponder</c>
    /// 链往上走到第一个 <c>UIViewController</c> 是唯一的标准做法
    /// （UIResponder 链本来就是 Apple 为此设计的）。
    /// </para>
    ///
    /// <para>
    /// <b>兜底</b>：链上找不到时退到 <see cref="IOSContext.MainWindow"/> 的根控制器。
    /// 兜底而非抛异常 —— 与"拿不到锚点就退到不打开"是同一种失败观。
    /// </para>
    /// </summary>
    static UIViewController? FindPresentingController(UView anchor)
    {
        UIResponder? responder = anchor;
        while (responder is not null)
        {
            if (responder is UIViewController controller) return controller;
            responder = responder.NextResponder;
        }

        return IOSContext.MainWindow?.RootViewController;
    }

    /// <summary>
    /// <c>UIPopoverPresentationControllerDelegate</c> 同时接收自适应呈现与传统浮层的交互关闭通知。
    ///
    /// <para>
    /// 用子类而不是事件：<c>Delegate</c> 在 ObjC 侧是 <c>weak</c>，
    /// <see cref="PopupHandler._reporter"/> 那个字段就是为此存在的。
    /// </para>
    /// </summary>
    class PopoverCloseReporter(Action onClosed) : UIPopoverPresentationControllerDelegate
    {
        public override void DidDismiss(UIPresentationController presentationController)
            => onClosed();

        public override void DidDismissPopover(UIPopoverPresentationController popoverPresentationController)
            => onClosed();
    }

    sealed class DrawingPopoverCloseReporter(Action onClosed) : PopoverCloseReporter(onClosed)
    {
        // A drawing popup is anchored content even in the compact iPhone size class.
        public override UIModalPresentationStyle GetAdaptivePresentationStyle(
            UIPresentationController controller, UITraitCollection traits) => UIModalPresentationStyle.None;
    }
}
