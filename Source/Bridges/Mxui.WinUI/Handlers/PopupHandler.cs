using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
// MicaBackdrop / DesktopAcrylicBackdrop / SystemBackdrop 在 Media 下（只有 MicaKind 在
// Composition.SystemBackdrops 下）。这个 using 会带进一个 Microsoft.UI.Xaml.Media.Brush，
// 与 MicroSugar.Mxui.Media.Brush 构成 CS0104 二义 —— 所以下面一律写全名，
// 与 WindowHandler 同款处置。
using Microsoft.UI.Xaml.Media;
using IPopupHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPopup, MicroSugar.Mxui.PlatformView<Microsoft.UI.Xaml.Controls.Primitives.Popup>>;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// Core <see cref="IPopup"/> 的 WinUI 3 落地：原生
/// <c>Microsoft.UI.Xaml.Controls.Primitives.Popup</c>。
///
/// <para>
/// <b>为什么选 <c>Popup</c> 而不是 <c>Flyout</c></b>：两者都能承载任意内容与轻量关闭，
/// 但 <c>Flyout</c> <b>永远</b>是轻量关闭的，没有"不许自动关"的开关 ——
/// 而 <see cref="IPopup.StaysOpen"/> 是契约的一部分（带表单的浮层必须能不自动关）。
/// <c>Popup.IsLightDismissEnabled</c> 正好把这个选择权交出来了，所以选它。
/// 代价是少了一层默认样式（Flyout 自带阴影与圆角背景），
/// 需要的话由浮层内容自己画（放一个 <c>Border</c>）—— 这也与"内容由 Core 决定"一致。
/// </para>
///
/// <para>
/// <b>越界</b>：<c>ShouldConstrainToRootBounds = false</c>。不加这一条，WinUI 会把
/// 浮层裁剪在窗口内 —— 那正是 <see cref="IPopup"/> 要避免的事（见契约注释）。
/// </para>
///
/// <para>
/// <b>本平台对契约的兑现程度</b>：
/// <list type="bullet">
/// <item><see cref="IPopup.StaysOpen"/> → <c>IsLightDismissEnabled</c>，<b>完全支持</b>。</item>
/// <item>四条边 → <c>DesiredPlacement</c>，<b>完全支持</b>。</item>
/// <item><see cref="PopupPlacement.Relative"/> → 降级为 <c>Bottom</c>
///（WinUI 没有"覆盖锚点"这档）。</item>
/// <item><see cref="PopupPlacement.Center"/> → 降级为 <c>Auto</c>，
/// 交给系统挑一个放得下的方向 —— 这是最接近"我不指定方向"的一档。</item>
/// <item><see cref="IPopup.HasArrow"/> → <b>本平台不读</b>：WinUI 的 Popup 没有箭头概念，
/// 按契约"缺键不映射"静默忽略。</item>
/// <item>显式锚点按显示器工作区适配 <see cref="IPopup.FlipOnOverflow"/>；普通锚点由 WinUI 摆位。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>本平台的一条额外前置条件（2026-09-18 修）</b>：原生 <c>Popup</c> 是游离的，
/// WinUI 3 要求它在打开前<b>显式设 <c>XamlRoot</c></b>，否则抛
/// <c>COMException 0x8000FFFF</c>（原文 <i>"XamlRoot must be explicitly set for unparented popup."</i>）。
/// 这一条<b>只在浮层有 <c>Child</c> 时才触发</b>（没内容就不渲染、不校验），
/// 所以表现为"给浮层加内容反而崩"。桥内从锚点取 <c>XamlRoot</c>，取不到就不打开（不抛）。
/// 详情与实测记录见 <see cref="MapOpen"/> 内的注释。
/// </para>
///
/// <para>
/// <b>背景填充与背景材质（2026-09-18 补）</b>：本桥声明
/// <see cref="IBackgroundSetter"/> 与 <see cref="IPopupBackdropSetter"/> 两个能力。
/// <list type="bullet">
/// <item><b>填充</b>：原生 <c>Popup</c> 是 <c>FrameworkElement</c>（不是 <c>Control</c>），
/// <b>没有 <c>Background</c> 属性</b> —— 这是平台事实，不是本桥漏了。
/// 处置与 <see cref="WindowHandler"/> 同款：把填充落到<b>浮层内容根</b>上，
/// 且不重做画刷换算而是转交给内容根自己的 <see cref="IBackgroundSetter"/>。见 <see cref="ApplyContentBackground"/>。</item>
/// <item><b>材质</b>：<c>Popup.SystemBackdrop</c>（亚克力 / 云母）是"半透明"的正解。
/// 注意 WinUI 3 <b>不支持顶层窗口的逐像素真透明</b>，所以浮层拿不到"透出桌面"，
/// 只能拿到材质。见 <see cref="IPopupBackdropSetter"/> 与
/// <c>IPopupBackdropSetter.SetPopupBackdrop</c> 内的注释（cref 不能带参数列表，
/// 故此处写成 <c>&lt;c&gt;</c>）。</item>
/// </list>
/// </para>
/// </summary>
public class PopupHandler : ViewHandler<IPopup, PlatformView<Popup>>, IPopupHandler, IBackgroundSetter, IPopupBackdropSetter
{
    // 存成字段是为了 Disconnect 时能精确摘掉 —— 每次 new 一个 lambda 去 -= 是摘不掉的。
    EventHandler<object>? _onClosed;
    FrameworkElement? _placementChild;
    UIElement? _keyChild;

    void AttachKeyRouting(UIElement? child)
    {
        if (ReferenceEquals(_keyChild, child)) return;
        if (_keyChild is { } previous)
        {
            previous.RemoveHandler(UIElement.PreviewKeyDownEvent, (KeyEventHandler)Child_KeyDown);
            previous.RemoveHandler(UIElement.PreviewKeyUpEvent, (KeyEventHandler)Child_KeyUp);
        }
        _keyChild = child;
        if (child is null) return;
        // Popup itself does not raise routed key events. Its child needs an
        // entry point; OriginalSource ownership below avoids cross-tree duplicates.
        child.AddHandler(UIElement.PreviewKeyDownEvent, (KeyEventHandler)Child_KeyDown, handledEventsToo: true);
        child.AddHandler(UIElement.PreviewKeyUpEvent, (KeyEventHandler)Child_KeyUp, handledEventsToo: true);
    }

    void Child_KeyDown(object sender, KeyRoutedEventArgs e) => RouteKey(sender, e, true);
    void Child_KeyUp(object sender, KeyRoutedEventArgs e) => RouteKey(sender, e, false);
    void RouteKey(object sender, KeyRoutedEventArgs e, bool isDown)
    {
        if (!ReferenceEquals(sender, _keyChild) || VirtualView is not IPopup { IsOpen: true, Child: IView child } popup ||
            popup is MxObject { IsDisposed: true } || !ReferenceEquals(GetElement(popup.Child.Handler), _keyChild) ||
            _keyChild is not { } root || !WinUIKeyRouting.OwnsOrigin(root, e.OriginalSource)) return;
        WinUIKeyRouting.Route(e, isDown, child);
    }
    private void PlacementChanged(object? sender, object e) => ReportPlacement();
    private void ReportPlacement()
    {
        if (VirtualView is not IPopup { IsOpen:true } view || view is not IPopupPlacementFeedback ||
            GetElement(view.Child?.Handler) is not FrameworkElement child || !child.IsLoaded ||
            GetElement(view.PlacementTarget?.Handler) is not FrameworkElement anchor || !anchor.IsLoaded) return;
        var b=child.TransformToVisual(anchor).TransformBounds(new Windows.Foundation.Rect(0,0,child.ActualWidth,child.ActualHeight));
        PopupPlacementFeedback.Report(view,new Rect(b.X,b.Y,b.Width,b.Height));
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
    };

    protected override PlatformView<Popup> CreatePlatformElement()
    {
        var popup = new Popup
        {
            // 见类型注释：不裁到窗口内，浮层要能越出窗口边界。
            ShouldConstrainToRootBounds = false,
        };
        // 句柄填 nint.Zero：Popup 是纯 XAML 元素，没有 HWND（与 PanelHandler 的 Canvas 同款）。
        // 本框架只有 Window 那一层才需要真句柄（见 WindowHandler 的 WindowNative.GetWindowHandle）。
        return new PlatformView<Popup>(popup, nint.Zero, default!);
    }

    protected override void ConnectHandler(IPopup virtualView, PlatformView<Popup> platformView)
    {
        // 轻量关闭（点外部 / Esc）由 IsLightDismissEnabled 负责，关掉时只发 Closed。
        // 这一路必须回报给 Core —— 否则 IPopup.IsOpen 一直停在 true，
        // 下一次 Open() 被"幂等"挡住，浮层从此再也打不开。
        // ⚠️ `PlatformView<T>.View` 声明为 `T?`（`base.View as T`），解引用前必须守卫 ——
        // 本仓八个桥一律写 `if (platformView.View is { } x)`，直接 `.View.` 在 Debug 下是 CS8602 错误。
        if (platformView.View is not { } popup) return;

        _onClosed = (_, _) => virtualView.OnClosed(EventArgs.Empty);
        popup.Closed += _onClosed;
        popup.ActualPlacementChanged += PlacementChanged;
    }

    protected override void DisconnectHandler(IPopup virtualView, PlatformView<Popup> platformView)
    {
        // 先摘字段、再解引用原生控件：即使此刻取不到控件，委托字段也必须清掉 ——
        // 否则 handler 被复用到下一个视图时还挂着上一轮的 lambda。
        var onClosed = _onClosed;
        _onClosed = null;
        AttachKeyRouting(null);

        if (platformView.View is not { } popup) return;

        if (onClosed is not null) popup.Closed -= onClosed;
        popup.ActualPlacementChanged -= PlacementChanged;
        if (_placementChild is not null) _placementChild.LayoutUpdated -= PlacementChanged;
        _placementChild=null;

        // 收起浮层。上面已摘钩，所以这一次不会再有 Closed 回到 Core —— 与 GTK 侧同序。
        popup.IsOpen = false;
        // Retiring the handler also releases the native visual-tree reference.
        // The shared popup's Child can already have been cleared without a mapper update.
        popup.Child = null;
    }

    static Popup? GetPopup(IPopupHandler? handler) => handler?.PlatformView?.View;

    static UIElement? GetElement(IViewHandler? handler) => handler?.PlatformView?.View as UIElement;

    /// <summary>把浮层内容挂进原生 Popup。</summary>
    static void MapChild(IPopupHandler handler, IPopup view)
    {
        if (GetPopup(handler) is not { } popup) return;
        var child = GetElement(view.Child?.Handler);

        if (!ReferenceEquals(popup.Child, child))
            popup.Child = child;
        var self=(PopupHandler)handler;
        self.AttachKeyRouting(child);
        if (!ReferenceEquals(self._placementChild,child))
        {
            if (self._placementChild is not null) self._placementChild.LayoutUpdated -= self.PlacementChanged;
            self._placementChild=child as FrameworkElement;
            if (self._placementChild is not null) self._placementChild.LayoutUpdated += self.PlacementChanged;
        }

        // 内容换了（或首次挂上），把浮层的背景补交给新的内容根。
        // 必须补这一下：Background 可能**早于** Child 被设（全局 ViewMapper 的键
        // 排在 PopupMapper 自己的键之前），那一刻内容根还不存在，值会被丢掉。
        ApplyContentBackground(view);
    }

    static void MapOpen(IPopupHandler handler, IPopup view, object? args)
    {
        if (GetPopup(handler) is not { } popup) return;

        // 锚点。PlacementTarget 收 FrameworkElement（比 UIElement 更具体，
        // 因为它要参与"相对摆位"）。拿不到就退到"不打开" ——
        // 宁可不动，也不要造出一个"开着但看不见、且再也关不掉"的状态。
        if (GetElement(view.PlacementTarget?.Handler) is not FrameworkElement anchor) return;

        // ★★ 必须在 IsOpen = true 之前显式设 XamlRoot（2026-09-18 修，此前是崩溃缺陷）。
        //
        // 原生 Popup 是**游离**的 —— CreatePlatformElement 建出它之后没有任何地方把它
        // 挂进视觉树。而 WinUI 3 对"无父元素的 Popup"有一条硬要求：开之前必须显式给
        // XamlRoot，否则抛
        //     COMException 0x8000FFFF "Catastrophic failure"
        //     XamlRoot must be explicitly set for unparented popup.
        //
        // **为什么症状是"一设 Child 就崩、不设 Child 反而正常"**（这正是本缺陷难查的地方）：
        // Popup 没有 Child 时 WinUI 不渲染任何东西，那条校验根本走不到；
        // 一旦有了 Child，开的时候要真的建立 popup 根，校验就触发了。
        // 所以"给浮层加内容"这个最自然的用法反而把它踩响。
        //
        // **为什么不能靠 PlacementTarget 自动推导**（本机实测，2026-09-18）：
        // 实验里 anchor 已经在窗口视觉树内、PlacementTarget 也指向了它，
        // 依然抛同一条异常 —— 锚点不提供 XamlRoot。只能自己从锚点身上取。
        //
        // 取不到 XamlRoot 就退到"不打开"，与上面拿不到锚点同一条处置：
        // 宁可不动，也不要抛异常（契约接口一律"绝不抛"）。
        // 锚点还没上屏时它的 XamlRoot 就是 null，这时确实没法开。
        if (anchor.XamlRoot is not { } xamlRoot) return;
        if (!ReferenceEquals(popup.XamlRoot, xamlRoot)) popup.XamlRoot = xamlRoot;

        popup.PlacementTarget = anchor;
        popup.DesiredPlacement = ToPlacementMode(view.Placement);
        popup.HorizontalOffset = view.HorizontalOffset;
        popup.VerticalOffset = view.VerticalOffset;
        if (view is IPopupAnchorBounds { AnchorBounds: Rect bounds })
        {
            var transform = anchor.TransformToVisual(null);
            var size = new Size(view.Width, view.Height);
            var local = PopupAnchorPlacement.Place(bounds, size, view.Placement, view.HorizontalOffset, view.VerticalOffset);
            var area = (view as IPopupPlacementRegion)?.PlacementRegion;
            if (AnchorWorkArea(xamlRoot, transform, bounds) is { } workArea)
            {
                var intersection = area is { } region ? WindowEnvironmentSnapshot.Intersect(workArea, region) : workArea;
                if (!intersection.IsEmpty) area = intersection;
            }
            if (area is { } placementArea)
            {
                var fitted = PopupAnchorPlacement.Fit(bounds, new Rect(local.X, local.Y, size.Width, size.Height),
                    placementArea, view.Placement, view.FlipOnOverflow);
                local = new Point(fitted.X, fitted.Y);
            }
            var origin = transform.TransformPoint(new Windows.Foundation.Point(local.X, local.Y));
            popup.PlacementTarget = null; popup.DesiredPlacement = PopupPlacementMode.Auto;
            popup.HorizontalOffset = origin.X; popup.VerticalOffset = origin.Y;
        }

        // StaysOpen = true 时关掉轻量关闭，浮层只能由代码显式 Close()。
        popup.IsLightDismissEnabled = !view.StaysOpen;

        popup.IsOpen = true;
        if(popup.IsOpen)view.OnOpened(EventArgs.Empty);
        ((PopupHandler)handler).ReportPlacement();
    }

    private static Rect? AnchorWorkArea(XamlRoot root, GeneralTransform toRoot, Rect bounds)
    {
        // Explicit offsets bypass WinUI's anchor placement. Convert the monitor's
        // physical work area to the same anchor-local DIPs as those offsets.
        var scale = root.RasterizationScale;
        if (scale <= 0 || toRoot.Inverse is not { } fromRoot ||
            !User32Interop.TryScreenToClient(WinUISoftKeyboard.WindowFor(root), 0, 0, out var clientX, out var clientY))
            return null;

        var center = toRoot.TransformPoint(new Windows.Foundation.Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2));
        var point = new Windows.Graphics.PointInt32((int)Math.Round(center.X * scale) - clientX,
            (int)Math.Round(center.Y * scale) - clientY);
        var display = DisplayArea.GetFromPoint(point, DisplayAreaFallback.Nearest);
        if (display is null) return null;

        var work = Displays.AbsoluteWorkArea(display);
        var area = fromRoot.TransformBounds(new Windows.Foundation.Rect((work.X + clientX) / scale,
            (work.Y + clientY) / scale, work.Width / scale, work.Height / scale));
        return new Rect(area.X, area.Y, area.Width, area.Height);
    }

    static void MapClose(IPopupHandler handler, IPopup view, object? args)
    {
        // 置 IsOpen = false 会触发 Closed → 回到 OnClosed，Core 的状态由那条路径清。
        // 这里不再手动调一次，避免 Closed 事件被发两遍。
        if (GetPopup(handler) is { } popup) popup.IsOpen = false;
    }

    static void MapIsPopupSupported(IPopupHandler handler, IPopup view, object? args)
    {
        if (args is not PopupSupportRequest request) return;
        request.TrySetResult(true);
    }

    // —— 背景填充：浮层自己没有表面，画在内容根上（2026-09-18 补）——
    //
    // 原生 Popup 是 **FrameworkElement（不是 Control）**，**根本没有 Background 属性** ——
    // 这不是本桥漏了，是平台事实。微软官方设计文档原文：
    //     "popups don't normally draw anything in the tree — they rely on their child elements"
    // 对照 FlyoutPresenter : ContentControl —— 它从 Control 继承了 Background，
    // 所以 Flyout "看起来自带背景"，而裸 Popup 没有。
    //
    // 于是与 WindowHandler 同一条处置（窗口的 WinUI Window 也没有 Background，同样画在内容根上）：
    // 把填充落到**浮层内容根元素**。
    //
    // 实现上**不重做一遍画刷换算**，而是把填充**转交给内容根自己的 handler** ——
    // 内容根是容器时它本来就声明了 IBackgroundSetter（八平台 PanelHandler 都声明），
    // 于是零换算、零第二份实现，还顺带继承了它那套"圆角填充走底层叠加 Border"的机制
    //（自己重写一遍换算就会把圆角那条路漏掉）。这与 WindowHandler 里
    // "贴图复用面板侧那一个转换出口……不留第二份实现，避免又出现'一边支持一边不支持'"是同一条理由。
    //
    // 边界：内容根不是容器、或它的 handler 不支持背景时，静默不生效 ——
    // 与 WindowHandler 的 `Content is not Panel → return` 完全同款。
    // 语义提醒：`Popup.Background` 与内容根自己的 `Background` 因此是**同一个出口**
    // （后设的压过先设的），二者不要同时用。
    void IBackgroundSetter.SetBackground(MicroSugar.Mxui.Media.Brush? brush)
        => ApplyContentBackground(VirtualView as IPopup);

    static void ApplyContentBackground(IPopup? view)
    {
        if (view is null) return;
        if (view.Child?.Handler is IBackgroundSetter setter) setter.SetBackground(view.Background);
    }

    // —— 背景材质：WinUI 的 Popup.SystemBackdrop（2026-09-18 补）——
    //
    // ★ 一条反直觉但已实测的事实：Popup.SystemBackdrop **只在"窗口化"浮层上才真正生效**
    //（官方设计文档：*"This property only has the proper effect when the popup is backed by a
    // separate Composition target. Today that means a windowed popup"*）。
    // 而本桥在 CreatePlatformElement 里硬设了 ShouldConstrainToRootBounds = false，
    // 于是浮层**必然**是窗口化的（运行时实测 IsConstrainedToRootBounds = false）——
    // 也就是说：**恰恰因为浮层被放进了自己的顶层窗口，这条路才可用**。
    //
    // 反过来说：WinUI 3 的顶层窗口**不支持逐像素真透明**（官方明确"默认不支持真正的窗口透明度控制"），
    // 所以浮层能拿到的是"半透明材质"，不是"透出桌面"。别把本能力理解成透明开关。
    void IPopupBackdropSetter.SetPopupBackdrop(WindowBackdropKind kind)
    {
        if (GetPopup(this) is not { } popup) return;

        // 系统不支持材质（Win11 以下）→ 撤下材质，与窗口侧同一条兜底。
        // 复用 WindowHandler 那一个判定，不留第二份 —— 两处的系统门槛必须是同一个。
        if (!WindowHandler.IsBackdropSupportedOnSystem(kind))
        {
            if (popup.SystemBackdrop is not null) popup.SystemBackdrop = null;
            return;
        }

        // 类型比较避免重复构造与赋值 —— 与窗口侧同款（材质对象重建会带来无谓的合成开销）。
        var currentType = popup.SystemBackdrop?.GetType();
        switch (kind)
        {
            case WindowBackdropKind.Mica:
                if (currentType != typeof(MicaBackdrop))
                    popup.SystemBackdrop = new MicaBackdrop();
                else if (popup.SystemBackdrop is MicaBackdrop mica && mica.Kind != MicaKind.Base)
                    mica.Kind = MicaKind.Base;
                break;

            case WindowBackdropKind.MicaAlt:
                if (currentType != typeof(MicaBackdrop))
                    popup.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
                else if (popup.SystemBackdrop is MicaBackdrop micaAlt && micaAlt.Kind != MicaKind.BaseAlt)
                    micaAlt.Kind = MicaKind.BaseAlt;
                break;

            case WindowBackdropKind.Acrylic:
            case WindowBackdropKind.AcrylicThin:
                if (currentType != typeof(DesktopAcrylicBackdrop))
                    popup.SystemBackdrop = new DesktopAcrylicBackdrop();
                break;

            default:
                // None / Solid / Transparent 以及认不出的取值：撤下材质。
                // Solid 与 Transparent 是"窗口表面"才有的概念（见 IPopupBackdropSetter 的注释），
                // 浮层要纯色填充请走 IView.Background。
                if (popup.SystemBackdrop is not null) popup.SystemBackdrop = null;
                break;
        }
    }

    /// <summary>
    /// 把契约的放置档位翻译成 WinUI 的 <c>PopupPlacementMode</c>。
    /// 降级策略见类型注释（Relative → Bottom，Center → Auto）。
    /// </summary>
    static PopupPlacementMode ToPlacementMode(PopupPlacement placement) => placement switch
    {
        PopupPlacement.Top => PopupPlacementMode.Top,
        PopupPlacement.Left => PopupPlacementMode.Left,
        PopupPlacement.Right => PopupPlacementMode.Right,
        PopupPlacement.Center => PopupPlacementMode.Auto,
        _ => PopupPlacementMode.Bottom,
    };
}
