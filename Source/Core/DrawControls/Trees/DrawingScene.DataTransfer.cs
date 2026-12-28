using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene : IDrawingDataTransferHost, IDrawingDataDropPreviewHost, IDrawingDragHost
{
    // The element that got DragEnter and has not got DragLeave or Drop.
    private IDrawingElement? _dragTarget;

    void IDrawingDragHost.RouteDrag(DragPhase phase, DragEventArgs args)
    {
        if (IsDisposed) return;
        if (phase == DragPhase.Leave) { ClearDataDropPreview(); LeaveDrag(args); return; }
        var point = new Point(args.X, args.Y);
        var files = this as IDrawingFileImportHost;
        var importsFiles = files?.CanImportFiles(args.Data, point) == true;
        var builtIn = importsFiles ? null : DropTarget(args.Data.Data, point);
        IDrawingElement? target = HitTest(point);
        while (target is not null && !ReferenceEquals(target, builtIn) &&
               !(target is DrawingElement { IsInputEnabled: true } element && DrawingDragDrop.GetAllowDrop(element))) target = target.VisualParent;
        DrawingDragEventArgs? routed = null;
        if (!ReferenceEquals(target, _dragTarget))
        {
            LeaveDrag(args);
            _dragTarget = target;
            if (target is not null) DrawingTree.RaiseEvent(target, DrawingDragRoutedEvents.DragEnter, routed = new(args, builtIn));
        }
        if (phase != DragPhase.Enter && target is not null && ReferenceEquals(target, _dragTarget) && IsMounted(target))
            DrawingTree.RaiseEvent(target, phase == DragPhase.Drop ? DrawingDragRoutedEvents.Drop : DrawingDragRoutedEvents.DragOver, routed = new(args, builtIn));
        if (routed is not null) { args.Effect = routed.Effect; args.Handled = routed.Handled; }
        args.HasNoTarget = target is null;
        if (phase == DragPhase.Drop) { _dragTarget = null; ClearDataDropPreview(); }
        else if (routed?.IsAcceptedByControl == true) CanDropData(args.Data.Data, point); // shows the feedback of the control
        else if (routed is not null) ClearDataDropPreview();
        if (args.Handled || !importsFiles) return;
        args.Effect = phase != DragPhase.Drop || files!.ImportFiles(args.Data, point) ? DragEffect.Copy : DragEffect.None;
        args.Handled = true;
    }

    private void LeaveDrag(DragEventArgs args)
    {
        var target = _dragTarget; _dragTarget = null;
        if (target is not null && IsMounted(target)) DrawingTree.RaiseEvent(target, DrawingDragRoutedEvents.DragLeave, new(args, null));
    }

    private bool IsMounted(IDrawingElement element)
    {
        if (element.IsDisposed) return false;
        IDrawingElement? node = element;
        while (node is not null && !ReferenceEquals(node, this)) node = node.VisualParent;
        return node is not null;
    }

    internal static Point ToLocal(Point position, IDrawingElement element)
    {
        var local = Local(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = position.X, Y = position.Y }, element);
        return new(local.X!.Value, local.Y!.Value);
    }

    internal static bool DropOn(IDrawingElement target, DataTransferPackage data, Point position)
        => target is IDrawingDataTransferTarget transfer ? transfer.DropData(data, position) : DrawingDragDrop.Drop(target, data, position);

    private void RouteDataDrag(DragPhase phase, DataDrag drag, Point position, ModifierKeys modifiers = ModifierKeys.None)
        => ((IDrawingDragHost)this).RouteDrag(phase, new(new DragData { Data = drag.Data }, position.X, position.Y, null, drag.Source, modifiers));

    /// <summary>Opt-in copy gesture. Native source bindings use this modifier for
    /// OS drag-out; without that capability it stays in the scene. Null leaves all
    /// gestures to controls. BeginDataDrag explicitly arms the same-scene path.</summary>
    public ModifierKeys? SelectionDragModifiers { get; set; }
    private sealed class DataDrag(IDrawingElement source, DataTransferPackage data, Point origin, int pointerId)
    {
        internal readonly IDrawingElement Source = source;
        internal readonly DataTransferPackage Data = data;
        internal readonly Point Origin = origin;
        internal readonly int PointerId = pointerId;
        internal bool Moved;
    }
    private DataDrag? _dataDrag;
    private IDrawingDataTransferSource? TransferSource(Point position)
    {
        IDrawingDataTransferSource? candidate = null;
        for (var element = HitTest(position); element is not null; element = element.VisualParent)
        {
            if (!CanUsePointerTarget(element) || !Usable(element)) continue;
            if (candidate is not null && element is IDrawingDataTransferSourceBoundary boundary && boundary.OwnsDataExport(candidate)) return boundary;
            if (candidate is null && element is IDrawingDataTransferSource source) candidate = source;
        }
        return candidate;
    }
    public DataTransferPackage CreateDragData(Point position)
        => IsDisposed ? DataTransferPackage.Empty : TransferSource(position)?.CreateTransferData() ?? DataTransferPackage.Empty;
    /// <summary>Arm a copy of the logical selection before normal press dispatch.
    /// Four DIP movement commits a drag; release, Escape, focus loss or cancellation
    /// always retires the snapshot. Existing selection is never moved or deleted.</summary>
    public bool BeginDataDrag(PointerEventArgs press)
    {
        if (IsDisposed || _dataDrag is not null || press.Phase != PointerPhase.Pressed || !PrimaryPress(press) ||
            press.X is not double x || press.Y is not double y || GetCapturedElement(press.PointerId) is not null) return false;
        try
        {
            if (TransferSource(new(x, y)) is not { } source) return false;
            if (!ReferenceEquals(DrawingTree.GetVisualRoot(source), this)) return false;
            var data = source.CreateTransferData(); if (data.Formats.Count == 0) return false;
            if (!CanUsePointerTarget(source) || !Usable(source) || GetCapturedElement(press.PointerId) is not null) return false;
            var pointerId = press.PointerId ?? 0;
            _dataDrag = new(source, data, new(x, y), pointerId);
            _captures.Add(pointerId, new PointerCapture(source) { IsMouse = press.Device == PointerDeviceType.Mouse }); press.Handled = true; return true;
        }
        catch (Exception error) when (error is ArgumentException or FormatException or InvalidOperationException) { return false; }
    }
    private bool MoveDataDrag(PointerEventArgs args)
    {
        if (_dataDrag is not { } drag || drag.PointerId != (args.PointerId ?? 0)) return false;
        args.Handled = true;
        if (args.Device == PointerDeviceType.Mouse)
        {
            TrackCursor(args);
            SetHover(HoverTarget(Target(args), _cursorPosition), args);
            if (!ReferenceEquals(_dataDrag, drag)) return true;
        }
        if (!CanUsePointerTarget(drag.Source) || !Usable(drag.Source) || !ReferenceEquals(DrawingTree.GetVisualRoot(drag.Source), this)) { CancelCapture(drag.PointerId); return true; }
        if (args.X is double x && args.Y is double y)
        {
            var dx = x - drag.Origin.X; var dy = y - drag.Origin.Y; drag.Moved |= dx * dx + dy * dy >= 16;
            if (drag.Moved) { ShowDragPreview(drag, new(x, y)); RouteDataDrag(DragPhase.Over, drag, new(x, y), args.Modifiers); }
        }
        return true;
    }
    private bool ReleaseDataDrag(PointerEventArgs args)
    {
        if (_dataDrag is not { } drag || drag.PointerId != (args.PointerId ?? 0)) return false;
        MoveDataDrag(args);
        if (!ReferenceEquals(_dataDrag, drag)) return true;
        _dataDrag = null; _captures.Remove(drag.PointerId); ClearDragPreview();
        try { RaiseCaptureLost(drag.Source, drag.PointerId); }
        finally { if (args.Device == PointerDeviceType.Mouse) RefreshMouseHover(drag.PointerId, args); }
        if (drag.Moved && CanUsePointerTarget(drag.Source) && Usable(drag.Source) && ReferenceEquals(DrawingTree.GetVisualRoot(drag.Source), this) && args.X is double x && args.Y is double y)
            RouteDataDrag(DragPhase.Drop, drag, new(x, y), args.Modifiers);
        else RouteDataDrag(DragPhase.Leave, drag, drag.Origin);
        return true;
    }
    private IDrawingElement? DropTarget(DataTransferPackage data, Point point)
    {
        var hit = HitTest(point);
        for (var element = hit; element is not null; element = element.VisualParent)
            if (element is IDrawingDataTransferBoundary boundary && (boundary is IDrawingScopedDataTransferBoundary scoped ? scoped.OwnsDataAt(data, hit!) : boundary.OwnsData(data)))
                return boundary.IsInputEnabled && boundary.CanAcceptData(data) ? boundary : null;
        for (var element = hit; element is not null; element = element.VisualParent)
            {
                if (element is IDrawingDataTransferTarget target && target.IsInputEnabled && target.CanAcceptData(data)) return target;
                if (DrawingDragDrop.Accepts(element, data)) return element; // standard DragDrop.AllowDrop + DropCommand
            }
        return null;
    }
    private IDrawingDataDropPreview? _dataDropPreview;
    public void ClearDataDropPreview()
    {
        var previous = _dataDropPreview; _dataDropPreview = null;
        if (previous is { IsDisposed: false }) previous.PreviewDataDrop(null, default);
    }
    public bool CanDropData(DataTransferPackage data, Point position)
    {
        var target = IsDisposed ? null : DropTarget(data, position);
        if (!ReferenceEquals(target, _dataDropPreview)) ClearDataDropPreview();
        if (target is IDrawingDataDropPreview preview)
        {
            _dataDropPreview = preview;
            preview.PreviewDataDrop(data, ToLocal(position, target));
        }
        return target is not null;
    }
    public bool DropData(DataTransferPackage data, Point position)
    {
        ClearDataDropPreview();
        if (IsDisposed || DropTarget(data, position) is not { } target) return false;
        return DropOn(target, data, ToLocal(position, target));
    }
}
