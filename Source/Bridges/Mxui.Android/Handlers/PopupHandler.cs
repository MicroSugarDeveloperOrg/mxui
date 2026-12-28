using Android.Graphics.Drawables;
using Android.Widget;
using System.Runtime.CompilerServices;
using IPopupHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPopup, MicroSugar.Mxui.PlatformView<Android.Widget.PopupWindow>>;
using AView = Android.Views.View;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// Core <see cref="IPopup"/> 的 Android 落地：原生 <c>Android.Widget.PopupWindow</c>。
///
/// <para>
/// <b>为什么是 <c>PopupWindow</c> 而不是 <c>PopupMenu</c> / <c>Dialog</c></b>：
/// <c>PopupMenu</c> 只吃菜单资源，塞不进任意内容；<c>Dialog</c> 是模态的、
/// 且会接管整屏 —— 而本契约的浮层是"挂在锚点旁边、不挡住其余界面"的轻量层。
/// <c>PopupWindow</c> 正好是"把任意 <c>View</c> 挂到某个锚点旁"的原生原语。
/// </para>
///
/// <para>
/// <b>轻量关闭</b>：走 <c>OutsideTouchable</c> + <c>Focusable</c>，不自己装监听。
/// <list type="bullet">
/// <item><see cref="IPopup.StaysOpen"/> = <c>false</c>（默认）→ 两者都 <c>true</c>：
///   点浮层之外即关，这是 <c>PopupWindow</c> 的标准语义。</item>
/// <item><see cref="IPopup.StaysOpen"/> = <c>true</c> → 两者都 <c>false</c>：
///   系统不再自动关闭，只有代码显式 <c>Dismiss()</c> 才关。</item>
/// </list>
/// ⚠️ <b><c>OutsideTouchable</c> 生效的前提是背景 Drawable 非 null</b> ——
/// Android 的触摸拦截走的是背景那条链路，没有背景时"点外部关闭"会静默失效。
/// 这是 <c>PopupWindow</c> 最著名的一个坑，所以本桥在构造时就装一个<b>透明</b>的
/// <c>ColorDrawable</c>（透明 = 不影响观感，只是让拦截链路成立）。
/// </para>
///
/// <para>
/// <b>关闭必须回报</b>：<c>DismissEvent</c> —— 轻量关闭这条路上 Core 不会收到任何通知，
/// 不回报 <see cref="IPopup.OnClosed"/> 的话 <see cref="IPopup.IsOpen"/> 会一直停在
/// <c>true</c>，浮层<b>第二次就打不开</b>（见 <see cref="IPopup"/> 契约注释）。
/// </para>
///
/// <para>
/// <b>为什么用 <c>ShowAtLocation</c> 而不是 <c>ShowAsDropDown</c></b>：
/// <c>ShowAsDropDown</c> 只能用"相对锚点的 x/y 偏移 + 一个 gravity"表达位置，
/// 而 gravity 与"浮层最终落在锚点哪一侧"的对应关系在 AOSP 里是<b>按位与</b>出来的
/// （<c>Gravity.Bottom</c> 那一位表示"贴到锚点上方"，与字面直觉相反），
/// 且各 API 级别行为有出入。本桥改为自己读锚点的屏幕坐标、
/// 按 <see cref="PopupPlacement"/> 算绝对位置，再用
/// <c>ShowAtLocation(..., Top|Left, x, y)</c> 落地 —— 换算只此一处、可读、可验证。
/// </para>
///
/// <para>
/// <b>本平台对契约的兑现程度</b>：
/// <list type="bullet">
/// <item>四条边（Bottom/Top/Left/Right）→ 自己算绝对坐标，<b>完全支持</b>。</item>
/// <item><see cref="PopupPlacement.Center"/> / <see cref="PopupPlacement.Relative"/> →
///   <b>不支持</b>，降级为 <see cref="PopupPlacement.Bottom"/>（与其它七桥同源）。</item>
/// <item><see cref="IPopup.StaysOpen"/> → <c>OutsideTouchable</c> / <c>Focusable</c>，
///   <b>完全支持</b>。</item>
/// <item><see cref="IPopup.HasArrow"/> → <b>本平台不读</b>：<c>PopupWindow</c> 没有箭头概念，
///   要画只能自己往背景 Drawable 上画。按契约"缺键不映射"静默忽略。</item>
/// <item><see cref="IPopup.FlipOnOverflow"/> → 本桥自己算绝对坐标，
///   MapOpen 使用共享工作区规则按 FlipOnOverflow 翻转并夹紧屏幕位置。</item>
/// <item><b>Esc 键</b> → <b>本平台无此语义</b>：Android 的"返回"是 BACK 键，
///   由 <c>Focusable</c> 那条路自动接管，与桌面四桥的 Esc 不是同一个东西。
///   <see cref="IPopup.StaysOpen"/> = <c>false</c> 时 BACK 会关掉浮层 —— 这是平台固有行为。</item>
/// </list>
/// </para>
///
/// </summary>
public class PopupHandler : ViewHandler<IPopup, PlatformView<PopupWindow>>, IPopupHandler, IBackgroundSetter
{
    private static readonly ConditionalWeakTable<AView, AView> WindowOwners = new();

    // 存成字段是为了 Disconnect 时能精确摘掉 —— 每次 new 一个 lambda 去 -= 是摘不掉的。
    EventHandler? _onDismiss;
    AView? _placementChild;
    private void PlacementChanged(object? sender, AView.LayoutChangeEventArgs e) => ReportPlacement();
    private void ClearPlacementChild()
    {
        var child = _placementChild;
        _placementChild = null;
        // Child rendering resources can already be gone when a popup is disconnected.
        if (child is { Handle: not 0 }) child.LayoutChange -= PlacementChanged;
    }
    private void ReportPlacement()
    {
        if (VirtualView is not IPopup { IsOpen:true } view || view is not IPopupPlacementFeedback ||
            GetView(view.Child?.Handler) is not { IsAttachedToWindow:true } child || GetView(view.PlacementTarget?.Handler) is not { IsAttachedToWindow:true } anchor) return;
        var a=new int[2]; var b=new int[2]; anchor.GetLocationOnScreen(a); child.GetLocationOnScreen(b);
        var scale=Dpi.Of(anchor);
        PopupPlacementFeedback.Report(view,new Rect((b[0]-a[0])/scale,(b[1]-a[1])/scale,child.Width/scale,child.Height/scale));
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

    protected override PlatformView<PopupWindow> CreatePlatformElement()
    {
        var context = AndroidContext.CurrentActivity
            ?? throw new InvalidOperationException(
                "AndroidContext.CurrentActivity is null. " +
                "Ensure MainActivity.OnCreate sets it before constructing views.");

        var popup = new PopupWindow(context);

        // 透明背景：<c>OutsideTouchable</c> 的生效前提，见类型注释。
        // 用 ColorDrawable 而不是"不设"—— 不设的话点外部关闭会静默失效。
        //
        // ⚠️ 注意这会覆盖掉主题给浮层的默认外观（阴影 / 圆角）：
        // Android 的阴影来自背景 Drawable。要阴影的话这里该换成主题里的
        // <c>?attr/popupBackground</c>，但那要在别处解析主题属性、本桥拿不到当前
        // 主题的资源 id —— 与"内容外观由 Core 决定"这条一致，本桥不额外加，
        // 需要阴影/圆角时在浮层内容里自己画一个带圆角的 Border。
        popup.SetBackgroundDrawable(new ColorDrawable(global::Android.Graphics.Color.Transparent));

        // Allow crossing the owner window; MapOpen fits placement to the screen work area.
        popup.ClippingEnabled = false;

        return new PlatformView<PopupWindow>(popup, nint.Zero, popup.Dispose);
    }

    protected override void ConnectHandler(IPopup virtualView, PlatformView<PopupWindow> platformView)
    {
        // 关闭必须回报给 Core —— 否则 IPopup.IsOpen 一直停在 true，
        // 下一次 Open() 被"幂等"挡住，浮层从此再也打不开。
        // ⚠️ `PlatformView<T>.View` 声明为 `T?`（`base.View as T`），解引用前必须守卫 ——
        // 本仓八个桥一律写 `if (platformView.View is { } x)`，直接 `.View.` 在 Debug 下是 CS8602 错误。
        if (platformView.View is not { } popup) return;

        _onDismiss = (_, _) =>
        {
            ClearWindowOwner(popup);
            virtualView.OnClosed(EventArgs.Empty);
        };
        popup.DismissEvent += _onDismiss;
    }

    protected override void DisconnectHandler(IPopup virtualView, PlatformView<PopupWindow> platformView)
    {
        // 先摘字段、再解引用原生控件：即使此刻取不到控件，委托字段也必须清掉 ——
        // 否则 handler 被复用到下一个视图时还挂着上一轮的 lambda。
        var onDismiss = _onDismiss;
        _onDismiss = null;
        ClearPlacementChild();

        if (platformView.View is not { Handle: not 0 } popup) return;

        if (onDismiss is not null) popup.DismissEvent -= onDismiss;

        ClearWindowOwner(popup);
        popup.Dismiss();
    }

    static PopupWindow? GetPopup(IPopupHandler? handler) => handler?.PlatformView?.View;

    static AView? GetView(IViewHandler? handler) => handler?.PlatformView?.View as AView;

    private static AView GetWindowOwner(AView anchor)
    {
        for (AView? current = anchor; current is not null; current = current.Parent as AView)
            if (WindowOwners.TryGetValue(current, out var owner)) return owner;
        return anchor.RootView ?? anchor;
    }

    private static void ClearWindowOwner(PopupWindow popup)
    {
        if (popup.ContentView is { } content) WindowOwners.Remove(content);
    }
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

    /// <summary>把浮层内容挂进原生 PopupWindow。</summary>
    static void MapChild(IPopupHandler handler, IPopup view)
    {
        if (GetPopup(handler) is not { } popup) return;
        var content = GetView(view.Child?.Handler);
        var self = (PopupHandler)handler;
        if (ReferenceEquals(self._placementChild, content) && ReferenceEquals(popup.ContentView, content)) return;
        self.ClearPlacementChild();
        popup.ContentView = content;
        if (content is null) return;
        self._placementChild = content;
        content.LayoutChange += self.PlacementChanged;

        // 内容换了（或首次挂上），把浮层的背景补交给新的内容根。
        // 必须补这一下：Background 可能**早于** Child 被设（全局 ViewMapper 的键
        // 排在 PopupMapper 自己的键之前），那一刻内容根还不存在，值会被丢掉。
        ApplyContentBackground(view);
    }

    static void MapOpen(IPopupHandler handler, IPopup view, object? args)
    {
        if (GetPopup(handler) is not { } popup) return;

        // Without an anchor, leave the popup closed. Only OnOpened acknowledges success.
        if (GetView(view.PlacementTarget?.Handler) is not { } anchor) return;

        // 内容尺寸（物理像素）。Core 已经量过一次（父容器为空时 Popup 自己
        // PerformLayout，见 View.InvalidateMeasure），量完的结果落在
        // MeasuredWidth / MeasuredHeight 上 —— 注意不是 LayoutParameters 里的
        // 那两个数（那是"给父容器的请求"，不是测量结果）。
        // 量不到（<= 0）时退到 WrapContent —— 让系统按内容自己撑，
        // 总比写一个 0 把浮层压没好。
        int popupWidth = WrapContent;
        int popupHeight = WrapContent;
        if (GetView(view.Child?.Handler) is { } content)
        {
            // First open precedes native View.measure. Core has already arranged
            // the content; use that authoritative DIP geometry before native size.
            var contentBounds = (view.Child as IView)?.LayoutRect ?? default;
            if (contentBounds.Width > 0) popupWidth = Dpi.ToPx(contentBounds.Width, anchor);
            else if (content.MeasuredWidth > 0) popupWidth = content.MeasuredWidth;
            if (contentBounds.Height > 0) popupHeight = Dpi.ToPx(contentBounds.Height, anchor);
            else if (content.MeasuredHeight > 0) popupHeight = content.MeasuredHeight;
        }

        popup.Width = popupWidth;
        popup.Height = popupHeight;

        // StaysOpen = false（默认）时点外部即关 —— 见类型注释里"背景必须非 null"那条。
        popup.OutsideTouchable = !view.StaysOpen;
        popup.Focusable = !view.StaysOpen;

        // 锚点的屏幕坐标（物理像素）。GetLocationOnScreen 需要 int[2]，填 [x, y]。
        var location = new int[2];
        anchor.GetLocationOnScreen(location);

        // 契约里的偏移是逻辑像素，本平台一律走 Dpi 这一个换算出口
        //（与 SetFrame 同源，避免同一个值两处用了不同单位）。
        int dx = Dpi.ToPx(view.HorizontalOffset, anchor);
        int dy = Dpi.ToPx(view.VerticalOffset, anchor);

        // "贴对侧边"的两档（上 / 左）要减掉浮层自身尺寸。尺寸没量出来时用的是
        // WrapContent(-2)，直接减会把它当成一个 2px 的宽高 —— 这里先归零，
        // 于是"没量出尺寸"时退化成"贴着锚点的那个角"，不会莫名偏移 2px。
        int measuredW = popupWidth > 0 ? popupWidth : 0;
        int measuredH = popupHeight > 0 ? popupHeight : 0;

        var (x, y) = ComputePosition(view.Placement, location[0], location[1],
            anchor.Width, anchor.Height, measuredW, measuredH, dx, dy);

        // Top|Left 时 x/y 就是绝对屏幕坐标 —— 与上面自己算出的值同义，不要再加 gravity 偏移。
        if (view is IPopupAnchorBounds { AnchorBounds: Rect bounds })
        {
            var local = PopupAnchorPlacement.Place(bounds,new Size(view.Width,view.Height),view.Placement,view.HorizontalOffset,view.VerticalOffset);
            x = location[0]+Dpi.ToPx(local.X,anchor); y = location[1]+Dpi.ToPx(local.Y,anchor);
        }
        // The popup may cross its owner's boundary, but should fit the visible
        // screen/IME work area. Use the same pixel coordinate system as native
        // anchor placement; keep the requested surface size unchanged.
        if (measuredW > 0 && measuredH > 0)
        {
            using var visible = new global::Android.Graphics.Rect();
            anchor.GetWindowVisibleDisplayFrame(visible);
            var area = new Rect(visible.Left, visible.Top, Math.Max(0, visible.Width()), Math.Max(0, visible.Height()));
            if (view is IPopupPlacementRegion { PlacementRegion: Rect region })
            {
                var screenRegion = new Rect(location[0] + Dpi.ToPx(region.X, anchor), location[1] + Dpi.ToPx(region.Y, anchor),
                    Dpi.ToPx(region.Width, anchor), Dpi.ToPx(region.Height, anchor));
                var intersection = WindowEnvironmentSnapshot.Intersect(area, screenRegion);
                area = intersection.IsEmpty ? screenRegion : intersection;
            }
            if (!area.IsEmpty)
            {
                var target = (view as IPopupAnchorBounds)?.AnchorBounds ??
                    new Rect(0, 0, Dpi.ToDp(anchor.Width, Dpi.Of(anchor)), Dpi.ToDp(anchor.Height, Dpi.Of(anchor)));
                var screenAnchor = new Rect(location[0] + Dpi.ToPx(target.X, anchor), location[1] + Dpi.ToPx(target.Y, anchor),
                    Dpi.ToPx(target.Width, anchor), Dpi.ToPx(target.Height, anchor));
                var fitted = PopupAnchorPlacement.Fit(screenAnchor, new Rect(x, y, measuredW, measuredH),
                    area, view.Placement, view.FlipOnOverflow);
                x = (int)Math.Round(fitted.X); y = (int)Math.Round(fitted.Y);
            }
        }
        if (popup.IsShowing) popup.Update(x,y,popupWidth,popupHeight);
        else
        {
            // Android rejects a subwindow as another subwindow's parent.
            // Keep the submenu anchored geometrically to its trigger, but use the
            // enclosing Activity or Dialog window to attach its native surface.
            var owner = GetWindowOwner(anchor);
            if (popup.ContentView is { } popupContent) WindowOwners.AddOrUpdate(popupContent, owner);
            try
            {
                popup.ShowAtLocation(owner, global::Android.Views.GravityFlags.Top
                    | global::Android.Views.GravityFlags.Left, x, y);
            }
            catch
            {
                ClearWindowOwner(popup);
                throw;
            }
        }

        view.OnOpened(EventArgs.Empty);
        ((PopupHandler)handler).ReportPlacement();
    }

    static void MapClose(IPopupHandler handler, IPopup view, object? args)
    {
        // Dismiss 会触发 DismissEvent → 回到 OnClosed，Core 的状态由那条路径清。
        // 这里不再手动调一次，避免 Closed 被发两遍。
        GetPopup(handler)?.Dismiss();
    }

    static void MapIsPopupSupported(IPopupHandler handler, IPopup view, object? args)
    {
        if (args is not PopupSupportRequest request) return;
        request.TrySetResult(true);
    }

    const int WrapContent = -2;   // ViewGroup.LayoutParams.WrapContent

    /// <summary>
    /// 按档位算出浮层左上角的<b>绝对屏幕坐标</b>（物理像素）。
    ///
    /// <para>
    /// 偏移的方向与 GTK / WinForms / Wasm 三桥一致 ——
    /// <see cref="IPopup.HorizontalOffset"/> / <see cref="IPopup.VerticalOffset"/>
    /// 是<b>屏幕轴向</b>的原始有符号偏移（x 正向右、y 正向下），作用在被锚定的那个角上，
    /// 不是"沿放置方向推开"。
    /// </para>
    ///
    /// <para>
    /// "贴对侧边"（上方 / 左侧）靠减去浮层自身尺寸实现，这也是为什么
    /// <see cref="MapOpen"/> 必须先定下 <c>Width</c> / <c>Height</c>。
    /// </para>
    /// </summary>
    static (int X, int Y) ComputePosition(
        PopupPlacement placement,
        int anchorX, int anchorY, int anchorW, int anchorH,
        int popupW, int popupH,
        int dx, int dy)
    {
        // 所有入参都已是物理像素：锚点坐标来自 GetLocationOnScreen，
        // 尺寸来自 View.Width/Height、MeasuredWidth/MeasuredHeight，偏移已过 Dpi.ToPx。
        return placement switch
        {
            // 下：左上角贴锚点左下角
            PopupPlacement.Bottom => (anchorX + dx, anchorY + anchorH + dy),
            // 上：下沿贴锚点上沿（减自身高度）
            PopupPlacement.Top => (anchorX + dx, anchorY + dy - popupH),
            // 右：左上角贴锚点右上角
            PopupPlacement.Right => (anchorX + anchorW + dx, anchorY + dy),
            // 左：右沿贴锚点左沿（减自身宽度）
            PopupPlacement.Left => (anchorX + dx - popupW, anchorY + dy),
            // 降级：Center / Relative → 底部
            _ => (anchorX + dx, anchorY + anchorH + dy),
        };
    }
}
