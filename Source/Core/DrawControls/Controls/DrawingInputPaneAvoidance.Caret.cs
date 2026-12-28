using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingInputPaneAvoidance
{
    private IDrawingElement? _avoidFocus;
    private Rect? _avoidCaret;
    private Size _avoidSize;
    private DrawingTransform _avoidTransform;
    private bool _avoidPending = true, _avoiding;
    private bool _schedulingAvoidance;
    private IDisposable? _avoidanceWork;
    private IDrawingElement? _paneChangeFocus;
    private HashSet<IDrawingElement>? _paneVisibleViewports;
    private void RememberVisibleCaretBeforePaneLayout()
    {
        _paneChangeFocus = null; _paneVisibleViewports = null;
        if (PaneCount == 0 || _scene is not { IsFocused: true, FocusedElement: { } focus, CaretBounds: { } caret } scene) return;
        for (var node = focus.VisualParent; node is not null && !ReferenceEquals(node, this); node = node.VisualParent)
            if (node is IDrawingContentScrollViewer && DrawingVisualGeometry.GetBounds(scene, node) is { } viewport && Contains(viewport, caret))
            { _paneChangeFocus = focus; (_paneVisibleViewports ??= new(DrawingElementIdentityComparer.Instance)).Add(node); }
    }
    private void SceneInvalidated(object? sender, EventArgs args) => AvoidFocusedCaret();
    private void CancelAvoidanceWork()
    {
        var work = _avoidanceWork; _avoidanceWork = null; work?.Dispose();
    }
    private void AvoidFocusedCaret(bool beforePaint = false)
    {
        if (_avoiding || IsDisposed) return;
        if (_scene is not { IsFocused: true, FocusedElement: { } focus } scene)
        { _paneChangeFocus = null; _paneVisibleViewports = null; return; }
        var local = (focus as ITextCaretSource)?.CaretBounds;
        if (!_avoidPending && _paneVisibleViewports is null && ReferenceEquals(focus, _avoidFocus) && Nullable.Equals(local, _avoidCaret)) return;
        if (local is null || PaneCount == 0 || !DrawingInputOwnership.IsWithin(focus, this))
        { _avoidPending = false; _avoidFocus = focus; _avoidCaret = local; _paneChangeFocus = null; _paneVisibleViewports = null; return; }
        // The nearest decorator owns the focused editor. Nested decorators must not
        // issue competing moves against the same input-pane observation.
        for (var node = focus.VisualParent; node is not null && !ReferenceEquals(node, this); node = node.VisualParent)
            if (node is DrawingInputPaneAvoidance) { _avoidPending = false; _avoidFocus = focus; _avoidCaret = local; return; }
        if (scene.IsRendering && !beforePaint)
        {
            if (_avoidanceWork is null && !_schedulingAvoidance)
            {
                _schedulingAvoidance = true;
                try
                {
                    var cancelled = false;
                    var work = scene.ScheduleBeforeRender(this, () => { _avoidanceWork = null; AvoidFocusedCaret(beforePaint: true); }, () => { cancelled = true; _avoidanceWork = null; });
                    if (cancelled || IsDisposed || !ReferenceEquals(_scene, scene)) work?.Dispose(); else _avoidanceWork = work;
                }
                finally { _schedulingAvoidance = false; }
            }
            return;
        }
        CancelAvoidanceWork();
        _avoidPending = false; _avoidFocus = focus; _avoidCaret = local;
        _avoiding = true;
        try
        {
            for (var node = focus.VisualParent; node is not null && !ReferenceEquals(node, this); node = node.VisualParent)
                if (node is IDrawingContentScrollViewer viewer && !node.IsDisposed &&
                    scene.CaretBounds is { } caret && TryAvoid(viewer, node, focus, caret))
                { _paneChangeFocus = null; _paneVisibleViewports = null; break; }
        }
        finally { if (beforePaint) { _paneChangeFocus = null; _paneVisibleViewports = null; } _avoiding = false; }
    }
    private bool TryAvoid(IDrawingContentScrollViewer viewer, IDrawingElement element, IDrawingElement focus, Rect caret)
    {
        var transform = ToScene(element);
        if (!AxisAligned(transform) || DrawingVisualGeometry.GetBounds(_scene!, element) is not { IsEmpty: false } visible) return false;
        var inverse = transform.Inverse();
        var viewport = DrawingEffectBounds.Transform(inverse, visible);
        caret = DrawingEffectBounds.Transform(inverse, caret);
        // Do not pull an intentionally scrolled-away editor back into view.
        var outside = !Contains(viewport, caret);
        if (outside && (!ReferenceEquals(_paneChangeFocus, _scene!.FocusedElement) || _paneVisibleViewports?.Contains(element) != true)) return false;
        var panes = new List<Rect>();
        double? dockedTop = null;
        for (var i = 0; i < PaneCount; i++)
            if (TryPaneInScene(i, out var pane))
            {
                var local = DrawingEffectBounds.Transform(inverse, pane);
                // The viewport may have already shrunk to the keyboard edge, including layout rounding.
                if (local.Left <= viewport.Left && local.Right >= viewport.Right &&
                    local.Bottom >= viewport.Bottom && local.Top <= viewport.Bottom + 0.5)
                    dockedTop = Math.Min(dockedTop ?? viewport.Bottom, local.Top);
                var clipped = WindowEnvironmentSnapshot.Intersect(viewport, local);
                if (!clipped.IsEmpty) panes.Add(clipped);
            }
        var minX = -viewer.HorizontalOffset; var maxX = viewer.ScrollableWidth - viewer.HorizontalOffset;
        var minY = -viewer.VerticalOffset; var maxY = viewer.ScrollableExtent - viewer.VerticalOffset;
        if (viewer is DrawingScrollViewer drawing)
        {
            if (drawing.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled) minX = maxX = 0;
            if (drawing.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled) minY = maxY = 0;
        }
        // Reveal a short editor in full at a docked keyboard. Large editors and floating panes use the caret.
        if (dockedTop is { } top && maxY > 0)
        {
            var available = new Rect(viewport.X, viewport.Top, viewport.Width, Math.Max(0, top - viewport.Top));
            var box = DrawingEffectBounds.Transform(inverse.Concat(ToScene(focus)), new Rect(focus.LayoutRect.Size));
            var distanceToEdge = box.Bottom - available.Bottom;
            if (distanceToEdge > 0 && distanceToEdge <= maxY)
            {
                var shifted = box.Offset(0, -distanceToEdge);
                if (Contains(available, shifted) && !Collides(shifted, panes))
                    return ScrollBy(viewer, new Point(0, distanceToEdge));
            }
        }
        if (!outside && !Collides(caret, panes)) return false;
        var xs = new List<double> { 0 }; var ys = new List<double> { 0 };
        if (outside)
        {
            xs.Add(caret.Left - viewport.Left); xs.Add(caret.Right - viewport.Right);
            ys.Add(caret.Top - viewport.Top); ys.Add(caret.Bottom - viewport.Bottom);
        }
        foreach (var pane in panes)
        {
            xs.Add(caret.Right - pane.Left); xs.Add(caret.Left - pane.Right);
            ys.Add(caret.Bottom - pane.Top); ys.Add(caret.Top - pane.Bottom);
        }
        var distance = double.PositiveInfinity; var move = Point.Zero;
        foreach (var x in xs)
            foreach (var y in ys)
            {
                if (x < minX || x > maxX || y < minY || y > maxY) continue;
                var target = caret.Offset(-x, -y); var cost = x * x + y * y;
                if (cost >= distance || !Contains(viewport, target) || Collides(target, panes)) continue;
                distance = cost; move = new Point(x, y);
            }
        return !double.IsPositiveInfinity(distance) && ScrollBy(viewer, move);
    }
    private static bool ScrollBy(IDrawingContentScrollViewer viewer, Point move)
    {
        var oldX = viewer.HorizontalOffset; var oldY = viewer.VerticalOffset;
        viewer.ScrollTo(Math.Max(0, oldX + move.X), Math.Max(0, oldY + move.Y));
        return viewer.HorizontalOffset != oldX || viewer.VerticalOffset != oldY;
    }
    private static bool Contains(Rect viewport, Rect target) => target.Left >= viewport.Left && target.Right <= viewport.Right && target.Top >= viewport.Top && target.Bottom <= viewport.Bottom;
    private static bool Collides(Rect target, List<Rect> panes)
    {
        foreach (var pane in panes)
            if (target.Left < pane.Right && target.Right > pane.Left && target.Top < pane.Bottom && target.Bottom > pane.Top) return true;
        return false;
    }
}
