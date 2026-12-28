namespace MicroSugar.Mxui.iOS;

/// <summary>UIKit 多格式拖入与复制拖出；UseDragDrop 装配 UIDragInteraction／UIDropInteraction，跨应用能力由系统决定。源数据与原生预览独立于绘制后端。</summary>
public sealed class DragDropProvider : IDragDropProvider, IDragDropDataFormats, ISystemDragSourceProvider
{
    public bool IsDragSourceSupported => true;
    public IDisposable? BindDragSource(IPlatformView view, ISystemDragSource source) => view.View is UIKit.UIView native ? new IosDragSource(native, source) : null;
    /// <inheritdoc />
    public bool IsSupported => true;
    public IReadOnlyList<string> DataFormats { get; }
    public DragDropProvider() : this(DataTransferFormats.Default) { }
    public DragDropProvider(IEnumerable<string> formats) => DataFormats = Array.AsReadOnly(formats.Select(DataTransferPackage.NormalizeFormat).Distinct().Take(DataTransferPackage.MaximumFormats).ToArray());
}
