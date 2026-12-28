using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Reusable visible-container hit test for independently implemented item viewports.</summary>
public static class DrawingItemsViewportHitTesting
{
    public static bool TryHit(IDrawingItemsViewport viewport, DrawingItemsControl? items, Point position,
        long revision, out DrawingItemsViewportHit hit)
    {
        hit = default;
        if (viewport.IsDisposed || !viewport.IsVisible || items is null || items.IsDisposed ||
            double.IsNaN(position.X) || double.IsInfinity(position.X) || double.IsNaN(position.Y) || double.IsInfinity(position.Y) ||
            !new Rect(0, 0, viewport.LayoutRect.Width, viewport.LayoutRect.Height).Contains(position.X, position.Y)) return false;
        var containers = items.ItemContainers; var indexes = items.RealizationIndexes;
        // Reverse visual order, matching the usual topmost hit policy.
        for (var i = containers.Count - 1; i >= 0; i--)
        {
            var row = containers[i];
            if (row.IsDisposed || !row.IsVisible || !row.IsHitTestVisible || i >= indexes.Count) continue;
            if (!TryGeometry(viewport, row, position, out var bounds)) continue;
            if (viewport.PresentationRevision != revision) return false;
            hit = new(indexes[i], bounds, revision); return true;
        }
        return false;
    }
    /// <summary>Actual geometry of one presented element, including ancestor transforms and clips.
    /// Useful for grids as well as item lists; does not estimate from logical offsets.</summary>
    public static bool TryGeometry(IDrawingElement viewport, IDrawingElement row, Point position, out Rect bounds)
    {
        bounds = default;
        if (viewport.IsDisposed || !viewport.IsVisible || row.IsDisposed || !row.IsVisible || !row.IsHitTestVisible ||
            !Finite(position.X) || !Finite(position.Y) ||
            !new Rect(0, 0, viewport.LayoutRect.Width, viewport.LayoutRect.Height).Contains(position.X, position.Y)) return false;
        var transform = DrawingTransform.Identity;
        IDrawingElement? current = row;
        for (; current is not null && !ReferenceEquals(current, viewport); current = current.VisualParent)
        {
            if (current.IsDisposed || !current.IsVisible) return false;
            transform = DrawingTransform.Translation(current.LayoutRect.X, current.LayoutRect.Y)
                .Concat(DrawingPresentation.GetTransform(current)).Concat(transform);
        }
        if (current is null) return false;
        var point = transform.Inverse().TransformPoint(position);
        if (!Finite(point.X) || !Finite(point.Y) ||
            !new Rect(0, 0, row.LayoutRect.Width, row.LayoutRect.Height).Contains(point.X, point.Y) ||
            row is IDrawingHitTestElement precise && !precise.ContainsPoint(point)) return false;
        for (current = row; current is not null; current = current.VisualParent)
        {
            if (current is IDrawingGeometryClip mask && !mask.ContainsClipPoint(point)) return false;
            if (current is IDrawingPresentationClip { PresentationClip: { } clip } && !clip.Contains(point.X, point.Y)) return false;
            if ((current.ClipToBounds || ReferenceEquals(current, viewport)) &&
                !new Rect(0, 0, current.LayoutRect.Width, current.LayoutRect.Height).Contains(point.X, point.Y)) return false;
            if (ReferenceEquals(current, viewport)) break;
            point = DrawingPresentation.GetTransform(current).TransformPoint(point);
            point = new Point(point.X + current.LayoutRect.X, point.Y + current.LayoutRect.Y);
        }
        var a = transform.TransformPoint(new(0, 0)); var b = transform.TransformPoint(new(row.LayoutRect.Width, 0));
        var c = transform.TransformPoint(new(0, row.LayoutRect.Height)); var d = transform.TransformPoint(new(row.LayoutRect.Width, row.LayoutRect.Height));
        var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)); var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        bounds = new(left, top, Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)) - left,
            Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y)) - top);
        return Finite(bounds.X) && Finite(bounds.Y) && Finite(bounds.Width) && Finite(bounds.Height) && !bounds.IsEmpty;
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
