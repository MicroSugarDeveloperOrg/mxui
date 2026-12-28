using System.Runtime.InteropServices.JavaScript;
using IPopupHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPopup, MicroSugar.Mxui.PlatformView<System.Runtime.InteropServices.JavaScript.JSObject>>;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// Core <see cref="IPopup"/> 的 Wasm 落地：脱离文档流的绝对定位
/// <c>&lt;div&gt;</c>，加 z-index 抬高层次。
///
/// <para>
/// <b>为什么没有"原生 popover 原语"这条路</b>：浏览器没有与桌面平台
/// <c>NSPopover</c> / <c>Popup</c> / <c>Gtk.Popover</c> 对等的东西。
/// <c>HTML popover attribute</c>（<c>popovertarget</c> + <c>popover</c>）是新近出现的
/// 原生原语，但<b>支持矩阵严重分裂</b>（Safari 17+ 才稳定，Firefox 默认关闭、
/// 旧 Edge 没有），且与桌面 popover 的能力差异很大：
/// 没有"按边吸附 / 翻边"、箭头要自己画、轻量关闭要靠 <c>:popover-open</c> 状态。
/// 为了不把"桌面与 Web 都能跑"这条基本承诺绑到一条正在变动的浏览器特性上，
/// 本桥走"绝对定位 div + 点外部关闭"这条更朴素的路 ———
/// 行为更可预测、调试更直接，与桌面四个桥的手感也最接近。
/// </para>
///
/// <para>
/// <b>挂载点</b>：<c>document.body</c>。理由：
/// <list type="bullet">
/// <item>需要脱离宿主窗口的视觉栈（z-index 高才不被页面其它东西盖住），所以不能挂在
///  Content 上 —— Content 自己可能只是窗口的某个子元素，处于普通文档流里。</item>
/// <item>不挂 <c>documentElement</c>：后者在某些浏览器上是 <c>&lt;html&gt;</c> 节点，
///  挂那里样式计算会按 html 算、不按 viewport 算，反而费周折。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>越界</b>：绝对定位天然不参与父级 <c>overflow</c> —— 与
/// <see cref="IPopup"/> 契约里"浮层能越出宿主窗口边界"那条天然契合，
/// 不用任何特殊样式。
/// </para>
///
/// <para>
/// <b>轻量关闭</b>：本平台没有"原生轻量关闭"语义，自己挂两条监听：
/// <list type="bullet">
/// <item><b>点外部</b> —— 浮层子树外的 <c>pointerdown</c> 都关（参考桌面四桥的
///  ItemClicked / AppFocusChange 综合语义）。判定做在 JS 侧，见
///  <see cref="PopupGeometry.OnOutsidePointerDown"/> 的注释。</item>
/// <item><b>Esc</b> —— 桌面四桥都把 Esc 算作轻量关闭的同源，浏览器里一条
///  <c>keydown</c> 监听就能兜住。</item>
/// </list>
/// <see cref="IPopup.StaysOpen"/> = <c>true</c> 时这两条全部摘掉，
/// 浮层只能由 <see cref="IPopup.Close"/> 关闭。
/// </para>
///
/// <para>
/// <b>本平台对契约的兑现程度</b>：
/// <list type="bullet">
/// <item>四条边（Bottom / Top / Left / Right）→ 按
///   <see cref="IPopup.PlacementTarget"/> 的文档矩形自己算位置，<b>完全支持</b>。</item>
/// <item><see cref="PopupPlacement.Center"/> / <see cref="PopupPlacement.Relative"/>
///   → 降级为 <see cref="PopupPlacement.Bottom"/>（与 GTK / GTK4 / WinUI 同源）：
///   本平台没有"覆盖"或"居中"的原生语义，按"贴锚点下沿、左边对齐"做最接近的事。</item>
/// <item><see cref="IPopup.StaysOpen"/> → 摘掉 / 装上"点外部"与 Esc 监听，
///   <b>完全支持</b>。</item>
/// <item><see cref="IPopup.HasArrow"/> → <b>本平台不读</b>：没有"指向锚点的箭头"概念，
///   按契约"缺键不映射"静默忽略。</item>
/// <item><see cref="IPopup.FlipOnOverflow"/> → 已知内容尺寸时，复用共享定位逻辑，
/// 在浏览器可见视口内翻边并约束位置。</item>
/// </list>
/// </para>
/// </summary>
public class PopupHandler : ViewHandler<IPopup, PlatformView<JSObject>>, IPopupHandler, IBackgroundSetter
{
    // 两条轻量关闭监听的句柄：On 时申请、Off 时释放。
    // 存的是 .NET 端的 token —— JS 端不持有回调引用，不会被 GC 误回收
    // （与 WindowHandler 的 _resizeHandle 同源）。
    int _outsidePointerHandle;
    int _escapeKeyHandle;
    Action? _onOutsidePointerDownCallback;
    Action? _onEscapeKeyCallback;
    int _geometryWatch;
    Action? _geometryCallback;
    JSObject? _geometryAnchor;
    private void StopGeometryWatch()
    { if (_geometryWatch!=0) PopupGeometry.UnwatchGeometry(_geometryWatch); _geometryWatch=0; _geometryCallback=null; _geometryAnchor=null; }
    private void ReportPlacement()
    {
        if (VirtualView is not IPopup { IsOpen:true } view || view is not IPopupPlacementFeedback ||
            GetDiv(this) is not { } popup || GetJsElement(view.PlacementTarget?.Handler) is not { } anchor) return;
        var a=PopupGeometry.GetAnchorRect(anchor); var b=PopupGeometry.GetAnchorRect(popup);
        if (a.Length<4 || b.Length<4) return;
        // DOM transforms may scale the anchor; report in its local DIP basis.
        var sx=view.PlacementTarget is IView target && target.LayoutRect.Width>0 && a[2]>0 ? target.LayoutRect.Width/a[2] : 1;
        var sy=view.PlacementTarget is IView targetHeight && targetHeight.LayoutRect.Height>0 && a[3]>0 ? targetHeight.LayoutRect.Height/a[3] : 1;
        PopupPlacementFeedback.Report(view,new Rect((b[0]-a[0])*sx,(b[1]-a[1])*sy,b[2]*sx,b[3]*sy));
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
        // ⚠️ 浮层**必须**自己接 SetFrame —— 基类的 ViewCommandMapper 是空的
        // （Core/Core/Handlers/ViewHandler.cs 里就是个没条目的 CommandMapper），
        // 不接就一个尺寸都收不到。桌面五桥不需要这条：原生 popover 自己会给内容
        // 量尺寸；浏览器里没有"自动包住内容"这回事，div 不写 width/height 就是 0。
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<JSObject> CreatePlatformElement()
    {
        // 浮层自己的"画布"：绝对定位、高 z-index、不参与文档流。
        // ⚠️ 这里故意**不**设置 left/top/transform —— Open 时按 Placement 算，
        // 由 MapOpen 一次性写完，避免"出生一次 + 开一次"两次样式写入。
        var div = DomApiInterop.CreateElement("div");
        DomApiInterop.SetStyle(div, "position", "absolute");
        DomApiInterop.SetStyle(div, "z-index", "9999");
        // 默认隐藏。挂载点在 Open（见 ConnectHandler 的注释），
        // 挂上去之后就靠 display 开关显隐，不再动 DOM 树。
        DomApiInterop.SetStyle(div, "display", "none");

        return new PlatformView<JSObject>(div, nint.Zero, div.Dispose);
    }

    protected override void ConnectHandler(IPopup virtualView, PlatformView<JSObject> platformView)
    {
        // MapOpen attaches the popup after its anchor/window are connected.
        // Construction can precede the window host. Appending on each open also
        // moves an existing popup above the title/body hosts without duplicating it.
    }

    protected override void DisconnectHandler(IPopup virtualView, PlatformView<JSObject> platformView)
    {
        // 摘掉两条轻量关闭监听。Open 时装上、关掉后由 MapClose 摘掉，
        // 这里再清一次 —— handler 被复用时不会留下悬挂监听。
        DetachLightDismiss();
        StopGeometryWatch();

        if (platformView.View is not { } div) return;

        // 主动隐藏 + 摘出文档：handler 都拆了，节点不该继续挂在 body 上。
        // RemoveChild 在 JS 侧已经判过"是不是我的直属子节点"（见 mxui.js），
        // 浮层从没打开过（也就从没挂上）时这一行是安全的空操作。
        DomApiInterop.SetStyle(div, "display", "none");
        DomApiInterop.RemoveChild(DomApiInterop.Body, div);
    }

    static JSObject? GetDiv(IPopupHandler? handler) => handler?.PlatformView?.View;

    // 非泛型 IViewHandler.PlatformView 是 IPlatformView，其 View 声明为 object
    // （见 Core/IPlatformView.cs），所以这里要 as 回 JSObject —— 拿不到就是"上屏了但不是本桥的元素"。
    static JSObject? GetJsElement(IViewHandler? handler) => handler?.PlatformView?.View as JSObject;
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
    /// 把浮层内容挂进 div。
    /// Wasm 侧没有 "Items" 这种结构 —— div 是普通块级容器，
    /// 子元素按 DOM 顺序追加；本桥目前承载"一个子视图"（与 GTK3 的 Bin 同形）。
    /// </summary>
    static void MapChild(IPopupHandler handler, IPopup view)
    {
        if (GetDiv(handler) is not { } div) return;
        if (GetJsElement(view.Child?.Handler) is not { } child) return;

        // 与 GTK3 / WinForms 同款策略：先 clear 再 append，避免"换内容时残留旧子元素"。
        DomApiInterop.ClearChildren(div);
        DomApiInterop.AppendChild(div, child);

        // 内容换了（或首次挂上），把浮层的背景补交给新的内容根。
        // 必须补这一下：Background 可能**早于** Child 被设（全局 ViewMapper 的键
        // 排在 PopupMapper 自己的键之前），那一刻内容根还不存在，值会被丢掉。
        ApplyContentBackground(view);
    }

    static void MapOpen(IPopupHandler handler, IPopup view, object? args)
    {
        if (GetDiv(handler) is not { } div) return;

        // 锚点。必须已经上屏 —— 没上屏就没有矩形，没法算位置。
        // 拿不到锚点就退到"不打开"（与四个桌面桥同源立场）。
        if (GetJsElement(view.PlacementTarget?.Handler) is not { } anchor) return;

        // Attach/raise only on the closed -> open transition. Native drawing
        // popups also call Open to update placement while already visible.
        // Moving their focused DOM subtree drops focus and can light-dismiss
        // the same popup from inside its own geometry update.
        if (!view.IsOpen) DomApiInterop.AppendChild(DomApiInterop.Body, div);

        // OnOpened acknowledges the platform transition after it is visible.

        // 1) 拿锚点的文档矩形（[x, y, w, h]，CSS px = 逻辑像素）。
        var rect = PopupGeometry.GetAnchorRect(anchor);
        var anchorOrigin = new Point(rect[0], rect[1]);
        if (view is IPopupAnchorBounds { AnchorBounds: Rect part })
            rect = new[] { rect[0]+part.X,rect[1]+part.Y,part.Width,part.Height };

        // Native drawing popups are measured before Open. They still live in
        // this document, so fit against the browser viewport, not the OS display.
        double left, top; string transform;
        var size = view.LayoutRect.Size;
        var viewport = PopupGeometry.GetViewportRect();
        if (size.Width > 0 && size.Height > 0 && viewport.Length >= 4 && viewport[2] > 0 && viewport[3] > 0)
        {
            var anchorBounds = new Rect(rect[0],rect[1],rect[2],rect[3]);
            var origin = PopupAnchorPlacement.Place(anchorBounds,size,view.Placement,view.HorizontalOffset,view.VerticalOffset);
            var area = new Rect(viewport[0],viewport[1],viewport[2],viewport[3]);
            if (view is IPopupPlacementRegion { PlacementRegion: Rect region })
            {
                var documentRegion = region.Offset(anchorOrigin.X, anchorOrigin.Y);
                var visibleRegion = WindowEnvironmentSnapshot.Intersect(area, documentRegion);
                area = visibleRegion.IsEmpty ? documentRegion : visibleRegion;
            }
            var fitted = PopupAnchorPlacement.Fit(anchorBounds,new Rect(origin.X,origin.Y,size.Width,size.Height),
                area,view.Placement,view.FlipOnOverflow);
            (left,top,transform) = (fitted.X,fitted.Y,"");
        }
        else (left,top,transform) = PopupGeometry.ComputePosition(
            view.Placement,rect,view.HorizontalOffset,view.VerticalOffset);

        DomApiInterop.SetStyle(div, "left", $"{left}px");
        DomApiInterop.SetStyle(div, "top", $"{top}px");
        DomApiInterop.SetStyle(div, "transform", transform);
        DomApiInterop.SetStyle(div, "display", "block");

        // 3) 装上轻量关闭监听。StaysOpen = true 时不挂（浮层只能由 Close 关闭）。
        var self = (PopupHandler)handler;
        if (view.StaysOpen)
        {
            // handler 复用时把之前挂的也摘掉。
            self.DetachLightDismiss();
        }
        else
        {
            if (self._outsidePointerHandle == 0)
            {
                self._onOutsidePointerDownCallback = () => self.OnOutsidePointerDown(view);
                self._outsidePointerHandle = PopupGeometry.OnOutsidePointerDown(div, self._onOutsidePointerDownCallback);
            }
            // Drawing surfaces route Escape through Window -> DrawingScene;
            // a second native listener would bypass IME and held-key ownership.
            if (view is not IPopupDrawingSurface && self._escapeKeyHandle == 0)
            {
                self._onEscapeKeyCallback = () => self.OnEscape(view);
                self._escapeKeyHandle = PopupGeometry.OnEscapeKey(self._onEscapeKeyCallback);
            }
        }

        view.OnOpened(EventArgs.Empty);
        if (view is IPopupPlacementFeedback)
        {
            if (!ReferenceEquals(self._geometryAnchor,anchor)) self.StopGeometryWatch();
            if (self._geometryWatch==0)
            { self._geometryAnchor=anchor; self._geometryCallback=() => MapOpen(self,view,null); self._geometryWatch=PopupGeometry.WatchGeometry(div,anchor,self._geometryCallback); }
            self.ReportPlacement();
        }
    }

    /// <summary>
    /// 收 Core 量出来的浮层尺寸。
    ///
    /// <para>
    /// <b>为什么浮层也要接 SetFrame</b>：本桥的 div 里唯一的子节点是
    /// <c>Border</c>（<c>position:absolute</c>），而<b>绝对定位的元素是脱离文档流的</b> ——
    /// 它不撑开父级。于是"不写尺寸的 div + 绝对定位的子节点"= 一个 <b>0×0</b> 的盒子。
    /// 后果不止是"看着空"：<see cref="PopupGeometry.ComputePosition"/> 给
    /// <see cref="PopupPlacement.Top"/> 用的 <c>translateY(-100%)</c> 是按<b>元素自身高度</b>
    /// 算的，高度为 0 时它一步都不会挪，"浮在上方"就变成了"压在锚点上"。
    /// 桌面五桥没有这个问题：原生 popover 自己按内容定尺寸。
    /// </para>
    ///
    /// <para>
    /// <b>为什么只写 width / height，不写 left / top</b>：浮层的位置不由 Core 算
    /// （见 <c>Popup</c> 的类型注释），Core 那一趟 <c>PerformLayout</c> 传来的
    /// 永远是 <c>(0,0)</c>。left / top 由 <see cref="MapOpen"/> 按锚点矩形独占地写 ——
    /// 这里再写一遍会在"浮层开着时内容触发一次重排"的情况下把位置打回左上角。
    /// </para>
    /// </summary>
    static void MapSetFrame(IPopupHandler handler, IPopup view, object? args)
    {
        if (args is not Rect rect) return;
        if (GetDiv(handler) is not { } div) return;

        var w = $"{rect.Width}px";
        var h = $"{rect.Height}px";
        var changed = DomApiInterop.GetStyle(div,"width") != w || DomApiInterop.GetStyle(div,"height") != h;
        if (DomApiInterop.GetStyle(div, "width") != w) DomApiInterop.SetStyle(div, "width", w);
        if (DomApiInterop.GetStyle(div, "height") != h) DomApiInterop.SetStyle(div, "height", h);
        if (changed && view.IsOpen) MapOpen(handler,view,null);
    }

    /// <summary>
    /// 关闭浮层 —— 本桥<b>所有</b>关闭路径（Core 的 <c>Close</c> 命令、点外部、Esc）的唯一汇合点。
    ///
    /// <para>
    /// <b>为什么必须在这里回报 <see cref="IPopup.OnClosed"/></b>：Core 的
    /// <c>Popup.Close()</c> 只下命令、自己不碰状态（与 <c>Window.Close()</c> 同款），
    /// 状态清零与 <c>Closed</c> 事件全指望平台这条回执。本桥曾经因为
    /// "Core 调用 Close 时已经把 <c>IsOpen</c> 清成 false 了"而刻意不回报 ——
    /// 那是**在依赖一个 Core 已经不再提供的行为**：Core 改成不下手之后，
    /// 不回报就等于 <c>Closed</c> 永不触发、<c>IsOpen</c> 永远停在 <c>true</c>。
    /// 桌面七桥都是"原生关闭事件 → OnClosed"，本桥靠这条回调补齐同样的回执。
    /// </para>
    ///
    /// <para>
    /// <b>重复回报是安全的</b>：<see cref="IPopup.OnClosed"/> 自带幂等守卫
    /// （状态已清就直接返回），所以某条路径先报过一次、这里再报一次也不会重复发事件。
    /// </para>
    /// </summary>
    static void MapClose(IPopupHandler handler, IPopup view, object? args)
    {
        // 顺序：先本地收干净（隐藏 div + 摘监听），最后才回报 Core。
        // 反过来（先回报、再隐藏）会让用户挂在 Closed 上的处理器运行时，
        // 看到一个"Core 说已经关了、DOM 里却还挂着"的浮层；更糟的是
        // 处理器里若再调 Open()，随后的隐藏会把刚打开的浮层又打回去。
        //
        // 隐藏 div：display:none 让它从渲染树里出来（同时把鼠标事件归还给页面）。
        if (GetDiv(handler) is { } div)
            DomApiInterop.SetStyle(div, "display", "none");

        ((PopupHandler)handler).DetachLightDismiss();
        ((PopupHandler)handler).StopGeometryWatch();

        view.OnClosed(EventArgs.Empty);
    }

    static void MapIsPopupSupported(IPopupHandler handler, IPopup view, object? args)
    {
        if (args is not PopupSupportRequest request) return;
        request.TrySetResult(true);
    }

    void DetachLightDismiss()
    {
        if (_outsidePointerHandle != 0)
        {
            DomApiInterop.Off(_outsidePointerHandle);
            _outsidePointerHandle = 0;
        }
        if (_escapeKeyHandle != 0)
        {
            DomApiInterop.Off(_escapeKeyHandle);
            _escapeKeyHandle = 0;
        }
    }

    /// <summary>
    /// "点在浮层外"回调 —— 只在浮层子树外才被调用（判定在 JS 侧完成）。
    ///
    /// <para>
    /// 本回调只负责转发到 <see cref="MapClose"/>：回报 Core 是那一个汇合点的职责，
    /// 这里再报一次虽然被幂等守卫挡掉、但会让"哪条路径报了 Core"变得两处不一致。
    /// </para>
    /// </summary>
    void OnOutsidePointerDown(IPopup view)
    {
        if (!view.IsOpen) return;
        MapClose(this, view, null);
    }

    /// <summary>
    /// Esc 键回调 —— 按桌面四桥的"键盘同源轻量关闭"语义。同样只转发到 <see cref="MapClose"/>。
    /// </summary>
    void OnEscape(IPopup view)
    {
        if (!view.IsOpen) return;
        MapClose(this, view, null);
    }
}
