namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingScrollViewer
{
    internal long ScrollRequestVersion { get; private set; }
    private IDisposable? _pendingViewportWork;
    private IDrawingElement? _pendingViewportRoot;

    // Input remains responsive while the frame realizes the latest spatial viewport once.
    // No content type name, DataGrid coupling, timer, or sample-level configuration is involved.
    private void ScrollFromInput(double horizontal, double vertical)
    {
        CancelViewportFocusReveal();
        if (_content is not IDrawingSpatialViewport || VisualRoot is not IDrawingFrameScheduler scheduler)
        { ScrollTo(horizontal, vertical); return; }
        var x = HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled ? 0 : Math.Min(horizontal, ScrollableWidth);
        var y = VerticalScrollBarVisibility == ScrollBarVisibility.Disabled ? 0 : Math.Min(vertical, ScrollableExtent);
        if (x == HorizontalOffset && y == VerticalOffset) return;
        ScrollRequestVersion++;
        if (!ReferenceEquals(_pendingViewportRoot, VisualRoot)) CancelPendingViewport();
        StopInertia();
        var previousX = _horizontalOffset; var previousY = _verticalOffset; var previousRequested = _requestedOffset;
        _horizontalOffset = x; _verticalOffset = _requestedOffset = y;
        try
        {
            if (_pendingViewportWork is null)
            {
                var root = VisualRoot; _pendingViewportRoot = root;
                var work = scheduler.ScheduleBeforeRender(this, FlushPendingViewport, CancelPendingViewport);
                if (work is null)
                {
                    _pendingViewportRoot = null;
                    _horizontalOffset = previousX; _verticalOffset = previousY; _requestedOffset = previousRequested;
                    ScrollTo(x, y); return;
                }
                if (ReferenceEquals(_pendingViewportRoot, root)) _pendingViewportWork = work;
                else work.Dispose();
            }
        }
        catch
        {
            CancelPendingViewport();
            _horizontalOffset = previousX; _verticalOffset = previousY; _requestedOffset = previousRequested;
            throw;
        }
        RaiseScrollChanged();
        InvalidateVisual();
    }

    private void FlushPendingViewport()
    {
        var root = _pendingViewportRoot;
        if (root is null) return;
        CancelPendingViewport();
        if (IsDisposed || !ReferenceEquals(VisualRoot, root) || _content is null) return;
        SyncViewport();
    }

    private void CancelPendingViewport()
    {
        var work = _pendingViewportWork; var pending = _pendingViewportRoot is not null;
        _pendingViewportWork = null; _pendingViewportRoot = null;
        work?.Dispose();
        // Accepted logical offsets survive detach; the next explicit layout applies them.
        if (pending && !IsDisposed) InvalidateViewportArrange();
    }
}
