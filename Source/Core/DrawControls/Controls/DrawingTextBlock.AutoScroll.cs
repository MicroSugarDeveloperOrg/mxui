using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBlock
{
    private IDisposable? _selectionScrollFrames;
    private IDrawingElement? _selectionScrollRoot;
    private Point? _selectionDragRootPoint;

    private static bool SelectionToRoot(IDrawingElement element, out IDrawingElement? root, out DrawingTransform matrix)
        => DrawingTextSelectionGeometry.ToRoot(element, out root, out matrix);
    private void TrackSelectionAutoScroll(Point local)
    {
        if (!CanSelect || !IsFocused || _selectionPointer is null ||
            !SelectionToRoot(this, out var root, out var matrix) || root is not IDrawingFrameClock clock)
        { StopSelectionAutoScroll(); return; }
        if (!ReferenceEquals(root, _selectionScrollRoot)) StopSelectionAutoScroll();
        _selectionScrollRoot = root;
        _selectionDragRootPoint = matrix.TransformPoint(local);
        if (!ScrollSelectionAncestors(0, false)) { StopSelectionAutoScroll(); return; }
        if (_selectionScrollFrames is not null) return;
        var frames = clock.SubscribeFrames(this, AdvanceSelectionAutoScroll, StopSelectionAutoScroll,
            DrawingFrameOptions.CancelOnFocusLost | DrawingFrameOptions.CancelWhenHidden);
        if (!ReferenceEquals(root, _selectionScrollRoot)) { frames?.Dispose(); return; }
        _selectionScrollFrames = frames;
        if (frames is null) StopSelectionAutoScroll();
    }
    private void StopSelectionAutoScroll()
    {
        var frames = _selectionScrollFrames;
        _selectionScrollFrames = null; _selectionScrollRoot = null; _selectionDragRootPoint = null;
        frames?.Dispose();
    }
    private bool SelectionScrollActive => CanSelect && IsFocused && _selectionPointer is not null &&
        _selectionDragRootPoint is not null && DisplayText == SelectionBuffer.Text &&
        SelectionToRoot(this, out var root, out _) && ReferenceEquals(root, _selectionScrollRoot);
    private bool AdvanceSelectionAutoScroll(TimeSpan delta)
    {
        if (!SelectionScrollActive) { StopSelectionAutoScroll(); return false; }
        var seconds = Math.Max(0, Math.Min(.05, delta.TotalSeconds));
        var moved = ScrollSelectionAncestors(seconds, true);
        if (!SelectionScrollActive) { StopSelectionAutoScroll(); return false; }
        if (seconds > 0 && !moved) { StopSelectionAutoScroll(); return false; }
        if (moved && SelectionToRoot(this, out _, out var matrix))
        {
            // Re-query the same physical contact after ScrollTo has arranged content.
            var point = matrix.Inverse().TransformPoint(_selectionDragRootPoint!.Value);
            _selectionPoint = _touchSelection ? new Point(point.X - _touchDragOffset.X, point.Y - _touchDragOffset.Y) : point;
            InvalidateVisual();
        }
        if (!ScrollSelectionAncestors(0, false)) { StopSelectionAutoScroll(); return false; }
        return true;
    }
    private bool ScrollSelectionAncestors(double seconds, bool apply)
    {
        if (!SelectionScrollActive || _selectionDragRootPoint is not { } contact) return false;
        var changed = false; var usedX = false; var usedY = false;
        // Each axis is consumed by the nearest viewport that can move. An exhausted
        // inner viewport leaves it available to its parent on this or the next frame.
        for (var node = VisualParent; node is not null && !ReferenceEquals(node, _selectionScrollRoot); node = node.VisualParent)
        {
            if (node is not IDrawingContentScrollViewer { Content: not null } scroll || !node.IsInputEnabled ||
                !SelectionToRoot(node, out var root, out var matrix) || !ReferenceEquals(root, _selectionScrollRoot)) continue;
            if (!IsSelectionContentDescendant(scroll.Content)) continue;
            var visible = new Rect(0, 0, scroll.ViewportWidth, scroll.ViewportHeight);
            var inverse = matrix.Inverse();
            // Only the part of this viewport exposed by rectangular ancestor clips
            // should drive edge motion (including the scene's client area).
            for (var clip = node.VisualParent; clip is not null; clip = clip.VisualParent)
            {
                if (!clip.ClipToBounds && !ReferenceEquals(clip, root)) continue;
                if (!SelectionToRoot(clip, out _, out var clipMatrix)) { visible = Rect.Zero; break; }
                var bounds = SelectionMapBounds(inverse.Concat(clipMatrix), new Rect(0, 0, clip.LayoutRect.Width, clip.LayoutRect.Height));
                var left = Math.Max(visible.Left, bounds.Left); var top = Math.Max(visible.Top, bounds.Top);
                visible = new Rect(left, top, Math.Max(0, Math.Min(visible.Right, bounds.Right) - left), Math.Max(0, Math.Min(visible.Bottom, bounds.Bottom) - top));
            }
            if (visible.Width <= 0 || visible.Height <= 0) continue;
            var point = inverse.TransformPoint(contact);
            double Speed(double coordinate, double start, double size)
            {
                var margin = Math.Min(24, size / 2);
                var low = start + margin - coordinate; var high = coordinate - start - size + margin;
                return low > 0 ? -Math.Min(700, 60 + low * 12) : high > 0 ? Math.Min(700, 60 + high * 12) : 0;
            }
            var x = usedX ? 0 : Speed(point.X, visible.Left, visible.Width);
            var y = usedY ? 0 : Speed(point.Y, visible.Top, visible.Height);
            if (scroll is IDrawingScrollBarHost policy)
            {
                if (policy.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled) x = 0;
                if (policy.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled) y = 0;
            }
            if (x < 0 && scroll.HorizontalOffset <= 0 || x > 0 && scroll.HorizontalOffset >= scroll.ScrollableWidth) x = 0;
            if (y < 0 && scroll.VerticalOffset <= 0 || y > 0 && scroll.VerticalOffset >= scroll.ScrollableExtent) y = 0;
            if (!apply) { if (x != 0 || y != 0) return true; continue; }
            var oldX = scroll.HorizontalOffset; var oldY = scroll.VerticalOffset;
            if (x == 0 && y == 0 || seconds == 0) continue;
            scroll.ScrollTo(Math.Max(0, oldX + x * seconds), Math.Max(0, oldY + y * seconds));
            usedX |= scroll.HorizontalOffset != oldX; usedY |= scroll.VerticalOffset != oldY;
            changed |= scroll.HorizontalOffset != oldX || scroll.VerticalOffset != oldY;
            if (!SelectionScrollActive) return changed; // ScrollChanged may remove or disable the owner.
        }
        return changed;
    }
    private bool IsSelectionContentDescendant(IDrawingElement content)
    {
        for (IDrawingElement? node = this; node is not null; node = node.VisualParent)
            if (ReferenceEquals(node, content)) return true;
        return false;
    }
    private void RefreshSelectionScrollPointer()
    {
        if (_selectionScrollFrames is null || !SelectionScrollActive ||
            !SelectionToRoot(this, out _, out var matrix)) return;
        var point = matrix.Inverse().TransformPoint(_selectionDragRootPoint!.Value);
        _selectionPoint = _touchSelection ? new Point(point.X - _touchDragOffset.X, point.Y - _touchDragOffset.Y) : point;
    }
    private static Rect SelectionMapBounds(DrawingTransform matrix, Rect bounds)
        => DrawingTextSelectionGeometry.MapBounds(matrix, bounds);
}
