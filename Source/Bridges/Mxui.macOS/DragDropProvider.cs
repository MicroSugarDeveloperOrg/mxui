namespace MicroSugar.Mxui.macOS;

/// <summary>AppKit 多格式拖入与复制拖出；UseDragDrop 装配系统拖放，以标准 UTI 和自定义 MIME 字节互通。原生会话结束前保留数据和预览。</summary>
public sealed class DragDropProvider : IDragDropProvider, IDragDropDataFormats, ISystemDragSourceProvider
{
    public bool IsDragSourceSupported => true;
    public IDisposable? BindDragSource(IPlatformView view, ISystemDragSource source) => view.View is AppKit.NSView native ? new MacDragSource(native, source) : null;
    /// <inheritdoc />
    public bool IsSupported => true;
    public IReadOnlyList<string> DataFormats { get; }
    public DragDropProvider() : this(DataTransferFormats.Default) { }
    public DragDropProvider(IEnumerable<string> formats) => DataFormats = Array.AsReadOnly(formats.Select(DataTransferPackage.NormalizeFormat).Distinct().Take(DataTransferPackage.MaximumFormats).ToArray());
}
