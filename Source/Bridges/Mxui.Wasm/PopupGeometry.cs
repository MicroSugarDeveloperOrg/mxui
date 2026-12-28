using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// 浮层（<see cref="IPopup"/>）定位与轻量关闭所需的 JS 通道集合。
///
/// <para>
/// 与 <see cref="DomApiInterop"/> 同一思路（<c>[JSImport("xxx", "mxui")]</c>），
/// 但只放 popup 专用的几条；通用 DOM 通道仍归 <see cref="DomApiInterop"/>。
/// </para>
///
/// <para>
/// <b>为什么"点浮层外"的判定做在 JS 侧</b>：本桥的事件通道（<see cref="DomApiInterop.On"/>
/// / <see cref="DomApiInterop.OnWindow"/>）只接受零参 <see cref="Action"/>。
/// 若把 <c>event.target</c> 封送回 .NET 再判包含关系，就得引入
/// <c>Action&lt;JSObject&gt;</c> 这套新的封送形态，还要在 .NET 侧维护
/// "最近一次 target"这种跨调用的可变状态 —— 多一个真相来源、多一处竞态。
/// 让 JS 在回调前先用 <c>Node.contains</c> 过滤掉"点在浮层内"，
/// .NET 侧收到的就是一个纯粹的"该关了"信号，零新机制、零状态。
/// </para>
/// </summary>
public static partial class PopupGeometry
{
    const string __mxui = "mxui";

    /// <summary>
    /// 读锚点元素的<b>文档</b>矩形（视口矩形 + 滚动量）。
    /// 返回 <c>[x, y, width, height]</c>，单位 CSS px（= 逻辑像素）。
    /// 元素还没上 DOM 时四个值都是 <c>0</c>，由 <see cref="PopupHandler"/> 判"没上屏"。
    /// </summary>
    [JSImport("getAnchorRect", __mxui)]
    public static partial double[] GetAnchorRect(JSObject element);
    /// <summary>Visible viewport in the same document CSS-pixel coordinates as GetAnchorRect.</summary>
    [JSImport("getPopupViewportRect", __mxui)]
    public static partial double[] GetViewportRect();
    [JSImport("watchPopupGeometry", __mxui)]
    public static partial int WatchGeometry(JSObject popup, JSObject anchor, [JSMarshalAs<JSType.Function>] Action callback);
    [JSImport("unwatchPopupGeometry", __mxui)]
    public static partial void UnwatchGeometry(int handle);

    /// <summary>
    /// 注册"点浮层外"监听：<c>document</c> 捕获阶段的 <c>pointerdown</c>，
    /// 目标不在 <paramref name="popupElement"/> 子树内才回调。
    ///
    /// <para>
    /// 用 <c>pointerdown</c> 而不是 <c>click</c>：浮层是被按钮的 <b>click</b> 打开的，
    /// 而 <c>pointerdown</c> 早于 <c>click</c> 派发，因此此刻注册不会收到
    /// "打开浮层的那一次交互" —— 不需要 <c>setTimeout</c> 绕开"开完秒关"。
    /// </para>
    /// </summary>
    /// <returns>句柄，交给 <see cref="DomApiInterop.Off"/> 移除。</returns>
    [JSImport("onOutsidePointerDown", __mxui)]
    public static partial int OnOutsidePointerDown(JSObject popupElement, [JSMarshalAs<JSType.Function>] Action callback);

    /// <summary>
    /// 注册 Esc 键监听（<c>window</c> 级 <c>keydown</c>，仅 <c>key === "Escape"</c> 时回调）。
    /// </summary>
    /// <returns>句柄，交给 <see cref="DomApiInterop.Off"/> 移除。</returns>
    [JSImport("onEscapeKey", __mxui)]
    public static partial int OnEscapeKey([JSMarshalAs<JSType.Function>] Action callback);

    /// <summary>
    /// 把契约的 <see cref="PopupPlacement"/> 与锚点矩形翻译成浮层该写的内联样式：
    /// <c>left</c> / <c>top</c> 加一条 <c>transform</c>。
    ///
    /// <para>
    /// <b>为什么需要 transform</b>：浮层的尺寸由内容决定、Open 时还测不出来，
    /// 而"贴在锚点上方 / 左侧"要求的是浮层的<b>对侧边</b>贴住锚点边。
    /// 纯 CSS 的 <c>translateY(-100%)</c> / <c>translateX(-100%)</c> 正好表达
    /// "以对侧边对齐"，不必先上屏量一次再改坐标（那会看到一帧跳动）。
    /// </para>
    ///
    /// <para>
    /// <b>偏移的方向</b>：与 GTK / WinForms 两桥一致 ——
    /// <c>HorizontalOffset</c> / <c>VerticalOffset</c> 是<b>屏幕轴向</b>的原始有符号偏移
    /// （x 正向右、y 正向下），作用在被锚定的那个角上，
    /// <b>不是</b>"沿放置方向推开"。所以 <see cref="PopupPlacement.Top"/> 下
    /// <c>VerticalOffset</c> 为正表示往下压、会与锚点重叠 —— 与 WinForms
    /// <c>Show(control, point, AboveRight)</c> 的行为同形。
    /// </para>
    ///
    /// <para>
    /// <b>降级</b>：<see cref="PopupPlacement.Center"/> / <see cref="PopupPlacement.Relative"/>
    /// 没有对应物，落 <see cref="PopupPlacement.Bottom"/>（贴在锚点下沿、左边对齐），
    /// 与 GTK / GTK4 / WinUI 同源。
    /// </para>
    /// </summary>
    /// <param name="placement">契约档位。</param>
    /// <param name="anchorRect">锚点文档矩形 <c>[x, y, w, h]</c>。</param>
    /// <param name="dx"><see cref="IPopup.HorizontalOffset"/>（逻辑像素，可负）。</param>
    /// <param name="dy"><see cref="IPopup.VerticalOffset"/>（逻辑像素，可负）。</param>
    /// <returns><c>(Left, Top, Transform)</c>，前两项单位 CSS px。</returns>
    public static (double Left, double Top, string Transform) ComputePosition(
        PopupPlacement placement,
        double[] anchorRect,
        double dx,
        double dy)
    {
        // 防御：矩形为空时退回锚点左上角，与"拿不到锚点就退"的语义一致。
        if (anchorRect is null || anchorRect.Length < 4) return (0d, 0d, "");

        var ax = anchorRect[0];
        var ay = anchorRect[1];
        var aw = anchorRect[2];
        var ah = anchorRect[3];

        return placement switch
        {
            // 下：浮层的**左上角**贴锚点左下角。
            PopupPlacement.Bottom => (ax + dx, ay + ah + dy, ""),

            // 上：浮层的**左下角**（下沿）贴锚点左上角 —— 靠 translateY(-100%) 表达，
            // 这样"上移"不需要预先知道浮层高度。
            PopupPlacement.Top => (ax + dx, ay + dy, "translateY(-100%)"),

            // 右：浮层的**左上角**贴锚点右上角。
            PopupPlacement.Right => (ax + aw + dx, ay + dy, ""),

            // 左：浮层的**右上角**（右沿）贴锚点左上角 —— translateX(-100%)。
            PopupPlacement.Left => (ax + dx, ay + dy, "translateX(-100%)"),

            // 降级：Center / Relative → 底部。
            _ => (ax + dx, ay + ah + dy, ""),
        };
    }
}
