using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public sealed class DrawingSystemDragCompletedEventArgs(SystemDragRequest request, DragEffect effect, bool canceled) : EventArgs
{
    public SystemDragRequest Request { get; } = request;
    public DragEffect Effect { get; } = effect;
    public bool Canceled { get; } = canceled;
}

public sealed partial class DrawingScene : ISystemDragSource
{
    /// <summary>Requires SelectionDragModifiers opt-in. False keeps same-scene drag
    /// behavior but declines OS initiation; touch uses the native long-press gesture.</summary>
    public bool SystemDragEnabled { get; set; } = true;
    public Func<IDrawingDataTransferSource, DataTransferPackage, DrawingDragPreview>? DragPreviewFactory { get; set; }
    public Func<IDrawingDataTransferSource, DataTransferPackage, SystemDragPreview>? SystemDragPreviewFactory { get; set; }
    /// <summary>Return an already prepared file snapshot; native pointer callbacks
    /// must not synchronously generate or download files. The scene retains it.</summary>
    public Func<IDrawingDataTransferSource, DataTransferPackage, FileExportBatch?>? SystemDragFilesFactory { get; set; }
    public event EventHandler<DrawingSystemDragCompletedEventArgs>? SystemDragFinished;
    private IDrawingSystemDragSource? _preparedHandle, _activeHandle;
    private SystemDragRequest? _nativeDrag;
    private Guid _preparedDragId;
    private IDrawingDataTransferSource? _preparedDragSource;
    public bool IsSystemDragging => _nativeDrag is not null;
    private DrawingDragPreview? _dragPreview;
    private (IDrawingDataTransferSource Source, DataTransferPackage Data)? _touchDrag;
    private void CaptureTouchDrag(PointerEventArgs press)
    {
        _touchDrag = null;
        if (!SystemDragEnabled || SelectionDragModifiers is null || press.Device is not (PointerDeviceType.Touch or PointerDeviceType.Pen) ||
            press.X is not double x || press.Y is not double y || TransferSource(new(x, y)) is not { } source || source is not IDrawingDataExportPolicy { IsDataExportAllowed: true }) return;
        // A normal editor press can collapse selection before the OS recognizes a
        // long press. Preserve the immutable selection, never its native geometry.
        try { var data = source.CreateTransferData(); if (data.Formats.Count > 0) _touchDrag = (source, data); }
        catch (Exception error) when (error is ArgumentException or FormatException or InvalidOperationException) { }
    }
    private DrawingDragPreview MakeDragPreview(IDrawingDataTransferSource source, DataTransferPackage data)
    {
        var preview = DragPreviewFactory?.Invoke(source, data) ?? new DrawingDragPreview { Content = new SystemDragPreview(data.GetText() ?? "Copy").Label };
        if (preview.IsDisposed || preview.VisualParent is not null || preview.LogicalParent is not null) throw new InvalidOperationException("A drag preview must be a new, unattached element.");
        preview.IsHitTestVisible = false; preview.Focusable = false;
        return preview;
    }
    private void ShowDragPreview(DataDrag drag, Point position)
    {
        if (_dragPreview is null)
        {
            var preview = MakeDragPreview((IDrawingDataTransferSource)drag.Source, drag.Data);
            if (!ReferenceEquals(_dataDrag, drag)) { preview.Dispose(); return; }
            _dragPreview = preview;
            try { Children.Add(preview); }
            catch
            {
                if (ReferenceEquals(_dragPreview, preview)) _dragPreview = null;
                preview.Dispose();
                throw;
            }
        }
        if (_dragPreview is not { } active) return;
        active.Measure(320, 80);
        if (!ReferenceEquals(_dragPreview, active)) return;
        var width = Math.Min(320, Math.Max(1, active.DesiredSize.Width));
        var height = Math.Min(80, Math.Max(1, active.DesiredSize.Height));
        active.Arrange(new(Math.Max(0, Math.Min(position.X + 12, LayoutRect.Width - width)), Math.Max(0, Math.Min(position.Y + 12, LayoutRect.Height - height)), width, height));
    }
    private void ClearDragPreview()
    {
        var preview = _dragPreview; _dragPreview = null;
        if (preview is null) return;
        try { Children.Remove(preview); } finally { preview.Dispose(); }
    }
    public SystemDragRequest? PrepareSystemDrag(Point position, ModifierKeys? modifiers)
    {
        _preparedHandle = null; _preparedDragSource = null; _preparedDragId = default;
        if (!IsDisposed && SystemDragEnabled && _nativeDrag is null)
            for (var element = HitTest(position); element is not null; element = element.VisualParent)
                if (element is IDrawingSystemDragSource handle && Usable(handle))
                {
                    var local = Local(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = position.X, Y = position.Y }, handle);
                    var request = handle.PrepareSystemDrag(new(local.X!.Value, local.Y!.Value), modifiers);
                    if (request is not null) { _preparedHandle = handle; _preparedDragId = request.Id; }
                    return request;
                }
        if (IsDisposed || !SystemDragEnabled || _nativeDrag is not null || SelectionDragModifiers is not { } required ||
            modifiers is { } actual && actual != required || TransferSource(position) is not { } source) return null;
        if (!ReferenceEquals(DrawingTree.GetVisualRoot(source), this) || source is IDrawingDataExportPolicy { IsDataExportAllowed: false }) return null;
        var data = modifiers is null && _touchDrag is { } touch && ReferenceEquals(touch.Source, source) ? touch.Data : source.CreateTransferData();
        if (data.Formats.Count == 0) return null;
        SystemDragRequest Remember(SystemDragPreview native) { var request = new SystemDragRequest(data, native, SystemDragFilesFactory?.Invoke(source, data)); _preparedDragSource = source; _preparedDragId = request.Id; return request; }
        if (SystemDragPreviewFactory is { } nativePreview) return Remember(nativePreview(source, data));
        using var preview = MakeDragPreview(source, data);
        try { Children.Add(preview); preview.Measure(320, 80); return Remember(preview.CreateNativePreview()); }
        finally { Children.Remove(preview); }
    }
    public void SystemDragStarted(SystemDragRequest request)
    {
        if (request.Id == _preparedDragId && _preparedHandle is { } handle)
        {
            if (IsDisposed || !SystemDragEnabled || _nativeDrag is not null || !Usable(handle)) throw new InvalidOperationException("The drag handle is no longer available.");
            _preparedHandle = null; _preparedDragId = default;
            handle.SystemDragStarted(request); _activeHandle = handle; _nativeDrag = request;
            CancelAllCaptures(); ClearDragPreview(); _touchDrag = null; return;
        }
        if (IsDisposed || !SystemDragEnabled || SelectionDragModifiers is null || _nativeDrag is not null) throw new InvalidOperationException("The scene cannot start another drag.");
        if (request.Id != _preparedDragId || _preparedDragSource is not { } source || !Usable(source) || source is IDrawingDataExportPolicy { IsDataExportAllowed: false })
            throw new InvalidOperationException("The prepared source is no longer available for export.");
        _preparedDragSource = null; _preparedDragId = default; _nativeDrag = request;
        CancelAllCaptures(); ClearDragPreview(); _touchDrag = null;
    }
    public void SystemDragCompleted(SystemDragRequest request, DragEffect effect, bool canceled)
    {
        if (!ReferenceEquals(_nativeDrag, request)) return;
        _nativeDrag = null;
        var handle = _activeHandle; _activeHandle = null;
        handle?.SystemDragCompleted(request, effect, canceled);
        if (!IsDisposed) SystemDragFinished?.Invoke(this, new(request, effect, canceled));
    }
}
