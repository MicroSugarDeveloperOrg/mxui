namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingTreeDataGrid
{
    private DrawingTreeDataGridColumnHeader? _draggedHeader;
    private IDisposable? _headerScrollWork;
    private Point _headerDragPoint;
    internal int DraggedColumnIndex => _draggedHeader?.ColumnIndex ?? -1;

    internal void UpdateHeaderAutoScroll(DrawingTreeDataGridColumnHeader header, Point point)
    {
        _draggedHeader = header;
        _headerDragPoint = point;
        if (_headerScrollWork is not null || VisualRoot is not IDrawingFrameScheduler scheduler || Scroll is not { } scroll || DrawingVisualGeometry.GetBounds(this, scroll)is not { } bounds || HeaderScrollDelta(bounds, point) == 0)
            return;
        _headerScrollWork = scheduler.ScheduleBeforeRender(this, () =>
        {
            _headerScrollWork = null;
            if (_draggedHeader is not { IsPointerDragging: true } active || Scroll is not { } viewer || DrawingVisualGeometry.GetBounds(this, viewer)is not { } viewport)
                return;
            var delta = HeaderScrollDelta(viewport, _headerDragPoint);
            if (delta == 0)
                return;
            var previous = viewer.HorizontalOffset;
            viewer.ScrollTo(Math.Max(0, previous + delta), viewer.VerticalOffset);
            if (previous != viewer.HorizontalOffset)
                UpdateHeaderAutoScroll(active, _headerDragPoint);
        }, () => _headerScrollWork = null);
    }

    private double HeaderScrollDelta(Rect bounds, Point point)
    {
        var direction = point.X < bounds.Left + 24 ? -24 : point.X > bounds.Right - 24 ? 24 : 0;
        return FlowDirection == DrawingFlowDirection.RightToLeft ? -direction : direction;
    }

    internal void StopHeaderAutoScroll()
    {
        _draggedHeader = null;
        var work = _headerScrollWork;
        _headerScrollWork = null;
        work?.Dispose();
    }
}
