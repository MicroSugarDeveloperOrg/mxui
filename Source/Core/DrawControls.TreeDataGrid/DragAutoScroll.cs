namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingTreeDataGrid
{
    private IDisposable? _dragScrollWork;
    private Point _dragPoint;
    private DrawingTreeDataGridIndexPath _dragAnchor;
    internal int DraggedRowIndex => _dragPaths is null ? -1 : _active?.ModelIndexToRowIndex(_dragAnchor) ?? -1;

    private void UpdateDragAutoScroll(Point point)
    {
        _dragPoint = point;
        if (_dragScrollWork is not null || _dragPaths is null || VisualRoot is not IDrawingFrameScheduler scheduler || Scroll is null || DrawingVisualGeometry.GetBounds(this, Scroll)is not { } bounds || DragScrollDelta(bounds, point) == 0)
            return;
        _dragScrollWork = scheduler.ScheduleBeforeRender(this, () =>
        {
            _dragScrollWork = null;
            if (_dragPaths is null || Scroll is not { } scroll || DrawingVisualGeometry.GetBounds(this, scroll)is not { } viewport)
                return;
            var delta = DragScrollDelta(viewport, _dragPoint);
            if (delta == 0)
                return;
            var previous = scroll.VerticalOffset;
            scroll.ScrollBy(delta);
            if (previous != scroll.VerticalOffset)
            {
                UpdateRowDrag(_dragPoint, false);
                UpdateDragAutoScroll(_dragPoint);
            }
        }, () => _dragScrollWork = null);
    }

    private static double DragScrollDelta(Rect bounds, Point point) => point.Y < bounds.Top + 24 ? -16 : point.Y > bounds.Bottom - 24 ? 16 : 0;
    private void StopDragAutoScroll()
    {
        var work = _dragScrollWork;
        _dragScrollWork = null;
        work?.Dispose();
    }
}
