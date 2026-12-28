using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// OS 级拖放（v1 = 接收侧）的 GTK4 落地：给窗口挂 <c>Gtk.DropTarget</c> 控制器
/// （<c>GObject.Type.String</c> + <c>Preload=true</c> —— 进入即预载数据，
/// Enter/Motion/Drop 信号的 <c>Value</c> 才有内容），把信号参数（控件本地坐标 + 文本）
/// 经 <c>DragDrop.RouteSurfaceEnter</c> 系列喂回 Core。
///
/// <para>
/// <see cref="IDragDropProvider.IsSupported"/> 恒为 <c>true</c>：GTK4 的 DropTarget 是
/// 工具箱级能力。接线由 <see cref="WindowHandler"/> 在 <see cref="IDragDropProvider.IsSupported"/>
/// 为 <c>true</c> 时执行 —— 宿主忘了 <c>UseDragDrop&lt;DragDropProvider&gt;()</c> 就完全不碰。
/// </para>
///
/// <para>
/// <b>载荷</b>：v1 只提取文本，v1.1 起再加<b>文件</b>
/// —— 文本与文件挂在<b>两个 DropTarget</b> 上
/// （<c>G_TYPE_STRING</c> / <c>G_TYPE_STRV</c>），理由见 WindowHandler 接线处的注释。
/// ⚠️ 本桥<b>未实机验证</b>（本机无 GTK4 运行环境）—— 成员面经 GirCore 0.8.1 反射核实
///（信号参数是 DropTarget 的嵌套类：<c>EnterSignalArgs</c>/<c>MotionSignalArgs</c> 带 X/Y、
/// <c>DropSignalArgs</c> 带 Value/X/Y）。
/// </para>
/// </summary>
public class DragDropProvider : IDragDropProvider, IDragDropDataFormats, ISystemDragSourceProvider
{
    public bool IsDragSourceSupported => true;
    public IDisposable? BindDragSource(IPlatformView view, ISystemDragSource source) => view.View is Gtk.Widget widget ? new Gtk4DragSource(widget, source) : null;
    public IReadOnlyList<string> DataFormats { get; }
    public DragDropProvider() : this(DataTransferFormats.Default) { }
    public DragDropProvider(IEnumerable<string> formats) => DataFormats = Array.AsReadOnly(formats.Select(DataTransferPackage.NormalizeFormat).Distinct().Take(DataTransferPackage.MaximumFormats).ToArray());
    /// <inheritdoc />
    public bool IsSupported => true;
}
