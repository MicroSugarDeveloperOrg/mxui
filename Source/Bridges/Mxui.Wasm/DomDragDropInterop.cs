using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// 拖放（接收侧）的 JS 互操作 —— 与 <see cref="DomClipboardInterop"/> 同一条封送通道
///（函数实现在 <c>mxui.js</c> 的拖放段）。
///
/// <para>
/// <b>分工</b>：JS 侧在 window 上挂 <c>dragenter/dragover/dragleave/drop</c> 监听
///（拖放事件会从命中元素一路冒泡到 window，一次注册覆盖全页），做三件事 ——
/// <c>preventDefault</c>（否则浏览器不允许投放）、设置 <c>dropEffect="copy"</c>、
/// 把 <c>clientX/clientY</c>、<c>getData("text/plain")</c> 与拖入的文件数缓存成状态；C# 侧在
/// 事件回调里经 <see cref="GetDropState"/> 取回缓存，交给 <c>DragDrop.RouteSurface*</c>。
/// </para>
///
/// <para>
/// ⚠️ <b>浏览器"保护模式"</b>：dragenter/dragover 阶段 <c>getData</c> 恒返回空串
/// （数据只有 drop 时才可读）—— 所以 Over 阶段 text 为 <c>null</c>，最终文本在 drop 里才有
///（与 GTK3 的异步数据形状一致）。
/// </para>
///
/// <para>
/// <b>文件要分两步</b>（v1.1）：状态里只放"有几个文件"（<c>fileCount</c>），内容要另走
/// <see cref="ReadDroppedFiles"/> 异步取 —— 理由是 <c>FileReader</c> 没有同步形态，
/// 拿不到"drop 那一刻就现成的内容"。C# 侧只在 <c>fileCount &gt; 0</c> 时才去取，
/// 纯文本拖放的路径因此<b>一次 JS 往返都不多加</b>。
/// </para>
/// </summary>
public static partial class DomDragDropInterop
{
    [JSImport("setDropEffect", "mxui")]
    internal static partial void SetDropEffect(int effect);

    [JSImport("bindDragSource", "mxui")]
    internal static partial int BindDragSource(JSObject view,
        [JSMarshalAs<JSType.Function<JSType.Number, JSType.Number, JSType.Number, JSType.String>>] Func<double, double, int, string?> prepare,
        [JSMarshalAs<JSType.Function<JSType.Boolean>>] Func<bool> started,
        [JSMarshalAs<JSType.Function<JSType.Boolean>>] Action<bool> ended);
    [JSImport("unbindDragSource", "mxui")]
    internal static partial void UnbindDragSource(int handle);
    /// <summary>在 window 上挂四个拖放监听（幂等性由 JS 侧保证）。</summary>
    [JSImport("startDropWatching", "mxui")]
    public static partial void StartDropWatching();

    /// <summary>取最近一次拖放事件缓存的状态（JSON：<c>{ x, y, text, fileCount }</c>）。
    /// 未收到事件时返回空串。</summary>
    [JSImport("getDropState", "mxui")]
    [return: JSMarshalAs<JSType.String>]
    public static partial string GetDropState();

    /// <summary>把最近一次 drop 拖入的文件读成 base64（异步）。回调收一段 JSON：
    /// <c>[{ name, base64 }]</c>；没有文件时是 <c>"[]"</c>。
    /// 委托的参数类型必须写进 <c>JSType.Function&lt;&gt;</c>（只写 <c>JSType.Function</c>
    /// 会报 SYSLIB1072，见 <c>DomApiInterop.PickFile</c> 上那条注记）。</summary>
    [JSImport("readDroppedFiles", "mxui")]
    public static partial void ReadDroppedFiles(
        [JSMarshalAs<JSType.Function<JSType.String>>] Action<string> callback);
}
