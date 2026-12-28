using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// OS 级拖放（v1 = 接收侧）的 WinForms 落地：在窗口 Form 上注册 OLE drop 目标
/// （<c>AllowDrop</c> + 四个拖放事件），把原生事件翻译成根视图本地坐标（DIP）后
/// 经 <c>DragDrop.RouteSurfaceEnter</c> 系列喂回 Core ——
/// 目标解析与事件派发和应用内拖拽共用一套控制器。
///
/// <para>
/// <see cref="IDragDropProvider.IsSupported"/> 恒为 <c>true</c>：WinForms 的 OLE 拖放
/// 是系统级能力（Windows 95 起就有），没有"这个平台做不到"的分支。
/// 接线本身由 <see cref="WindowHandler"/> 在 <see cref="IDragDropProvider.IsSupported"/>
/// 为 <c>true</c> 时执行 —— 宿主忘了 <c>UseDragDrop&lt;DragDropProvider&gt;()</c> 就完全不碰 OLE。
/// </para>
///
/// <para>
/// <b>载荷</b>：v1 只提取文本（<c>CF_UNICODETEXT</c> → <see cref="Input.DragData.Text"/>），v1.1 起再加<b>文件</b>（<c>CF_HDROP</c> /
/// <c>DataFormats.FileDrop</c> → <see cref="Input.DragData.Files"/>，
/// ）；位图等其余格式仍等 v2 的 <c>DragItem</c> 抽象。
/// 效果反馈恒 <c>Copy</c>（<see cref="Input.DragEffect"/> 视觉未接，但保证拖放可以进行）。
/// </para>
/// </summary>
public class DragDropProvider : IDragDropProvider, ISystemDragSourceProvider
{
    public bool IsDragSourceSupported => true;
    public IDisposable? BindDragSource(IPlatformView view, ISystemDragSource source) => view.View is System.Windows.Forms.Control control ? new WinFormsDragSource(control, source) : null;
    /// <inheritdoc />
    public bool IsSupported => true;
}
