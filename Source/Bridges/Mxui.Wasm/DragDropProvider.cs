using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// OS 级拖放（v1 = 接收侧）的 Wasm 落地：在 window 上挂 HTML5 拖放监听
///（<c>dragenter/dragover/dragleave/drop</c>），把事件缓存成状态后经
/// <c>DragDrop.RouteSurfaceEnter</c> 系列喂回 Core（细节见
/// <see cref="DomDragDropInterop"/> 与 <c>mxui.js</c> 的拖放段）。
///
/// <para>
/// <see cref="IDragDropProvider.IsSupported"/> 恒为 <c>true</c>：HTML5 拖放是
/// 浏览器内置能力。接线由 <see cref="WindowHandler"/> 在
/// <see cref="IDragDropProvider.IsSupported"/> 为 <c>true</c> 时执行 —— 宿主忘了
/// <c>UseDragDrop&lt;DragDropProvider&gt;()</c> 就完全不碰。
/// </para>
///
/// <para>
/// <b>载荷</b>：v1 只提取文本（<c>dataTransfer.getData("text/plain")</c> →
/// <see cref="DragData.Text"/>），v1.1 起再加<b>文件</b>
/// （<c>dataTransfer.files</c>）—— 浏览器给不了路径，
/// 所以文件是「名字 + 内容流」，正是 <see cref="DragFile"/> 那个形状的来由。
/// ⚠️ 浏览器"保护模式"：文本只在 drop 可读（Over 阶段恒 null），与 GTK3 的异步形状一致；
/// 文件内容还要再等一轮 <c>FileReader</c>（见 <see cref="DomDragDropInterop"/>）。
/// </para>
/// </summary>
public class DragDropProvider : IDragDropProvider, ISystemDragSourceProvider
{
    public bool IsDragSourceSupported => true;
    public IDisposable? BindDragSource(IPlatformView view, ISystemDragSource source) => view.View is System.Runtime.InteropServices.JavaScript.JSObject element ? new WasmDragSource(element, source) : null;
    /// <inheritdoc />
    public bool IsSupported => true;
}
