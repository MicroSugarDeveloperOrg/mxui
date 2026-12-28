namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDataGridPresenter
{
    private DrawingDataGridColumn? _dragColumn;
    private DrawingDataGridColumnHeader? _dragHeader;
    private IDrawingFrameClock? _dragClock;
    private IDisposable? _dragFrames;
    private bool _stoppingDragClock;
    private Point _dragPosition;
    private bool _selectionDrag;
    internal void SetSelectionDrag(Point position) { _selectionDrag = true; _dragPosition = position; ScheduleDrag(); }
    internal void EndSelectionDrag() { _selectionDrag = false; if (_dragColumn is null) StopDragClock(); }
    private void ScheduleDrag()
    {
        if (VisualRoot is not IDrawingFrameClock clock || IsDisposed) return;
        if (!ReferenceEquals(_dragClock, clock)) StopDragClock();
        if (_dragFrames is not null) return;
        _dragClock = clock;
        IDisposable? frames;
        try { frames = clock.SubscribeFrames(this, delta =>
        { AdvanceDrag(delta); return _dragClock is not null; },
            () => { if (!_stoppingDragClock) { EndSelectionDrag(); CancelColumnDrop(); } },
            DrawingFrameOptions.CancelOnFocusLost | DrawingFrameOptions.CancelWhenHidden); }
        catch { EndSelectionDrag(); CancelColumnDrop(); throw; }
        if (!ReferenceEquals(_dragClock, clock)) { frames?.Dispose(); return; }
        _dragFrames = frames;
        if (_dragFrames is null) StopDragClock();
    }
    private void StopDragClock()
    {
        var frames = _dragFrames; _dragFrames = null; _dragClock = null;
        _stoppingDragClock = true;
        try { frames?.Dispose(); } finally { _stoppingDragClock = false; }
    }
    internal void AdvanceDrag(TimeSpan delta)
    {
        if (IsDisposed || _owner is not { IsDisposed: false, IsInputEnabled: true } owner ||
            _dragClock is not null && !ReferenceEquals(VisualRoot, _dragClock))
        { EndSelectionDrag(); CancelColumnDrop(); return; }
        if (_selectionDrag && !owner.IsPointerDragging) EndSelectionDrag();
        if (_dragColumn is not null && (!owner.CanUserReorderColumns || !_dragColumn.CanUserReorder || !owner.Columns.Contains(_dragColumn))) CancelColumnDrop();
        if (!_selectionDrag && _dragColumn is null) { StopDragClock(); return; }
        var seconds = Math.Max(0, Math.Min(.05, delta.TotalSeconds));
        double Edge(double position, double start, double end)
        {
            if (end <= start) return 0;
            var band = Math.Min(32, (end - start) / 2);
            return position < start + band ? -Math.Min(1, (start + band - position) / band) : position > end - band ? Math.Min(1, (position - end + band) / band) : 0;
        }
        var logicalX = (DrawingFlowLayout.IsRightToLeft(this) ? LayoutRect.Width - _dragPosition.X : _dragPosition.X) - RowHeaderExtent;
        var dx = logicalX >= FrozenViewportWidth ? Edge(logicalX, FrozenViewportWidth, ContentWidth) : 0;
        var dy = _selectionDrag ? Edge(_dragPosition.Y, owner.TotalColumnHeaderHeight, LayoutRect.Height) : 0;
        var oldX = HorizontalOffset; var oldY = VerticalOffset;
        ScrollTo(Math.Max(0, oldX + dx * 900 * seconds), Math.Max(0, oldY + dy * 900 * seconds));
        if (IsDisposed || owner.IsDisposed) { StopDragClock(); return; }
        if (_selectionDrag) owner.UpdateDraggedRange(_dragPosition);
        if (_dragColumn is { } column && _dragHeader is { IsDisposed: false } header) PreviewColumnDrop(column, header, _dragPosition, presenterCoordinates: true);
        if (oldX == HorizontalOffset && oldY == VerticalOffset || dx == 0 && dy == 0) StopDragClock();
    }
}
