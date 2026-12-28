using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Retained visual geometry, independent of accessibility visibility and traversal boundaries.</summary>
public static class DrawingVisualGeometry
{
    public static bool Contains(IDrawingElement root, IDrawingElement element)
    {
        if (root.IsDisposed || element.IsDisposed) return false;
        for (IDrawingElement? current = element; current != null; current = current.VisualParent)
        {
            if (!current.IsVisible) return false;
            if (ReferenceEquals(current, root)) return true;
        }
        return false;
    }

    /// <summary>Screen-independent axis-aligned bounds in root logical coordinates.</summary>
    public static Rect? GetBounds(IDrawingElement root, IDrawingElement element)
    {
        var rect = element.LayoutRect;
        return GetBounds(root, element, new Rect(0, 0, rect.Width, rect.Height));
    }

    /// <summary>Map an element-local rectangle into root logical coordinates.
    /// Rotation and skew are reported as their axis-aligned enclosing rectangle.</summary>
    public static Rect? GetBounds(IDrawingElement root, IDrawingElement element, Rect localRect)
    {
        using var presentation = DrawingPresentationScope.Enter();
        if (!Contains(root, element)) return null;
        if (HasProjection(root, element)) return ProjectedBounds(root, element, localRect);
        var toRoot = TransformToRoot(root, element);
        var result = Enclosing(toRoot, localRect);
        for (IDrawingElement? current = element; current != null; current = current.VisualParent)
        {
            if (current is IDrawingPresentationClip { PresentationClip: { } clip })
                result = Intersect(result, Enclosing(toRoot, clip));
            if ((current.ClipToBounds || ReferenceEquals(current, root)) && current.LayoutRect.Width > 0 && current.LayoutRect.Height > 0)
                result = Intersect(result, Enclosing(toRoot, new Rect(0, 0, current.LayoutRect.Width, current.LayoutRect.Height)));
            if (current is IDrawingGeometryClip { Clip: { } geometry })
                result = Intersect(result, geometry.Bounds is { IsEmpty: false } bounds ? Enclosing(toRoot, bounds) : Rect.Zero);
            if (ReferenceEquals(current, root)) break;
            var step = DrawingTransform.Translation(current.LayoutRect.X, current.LayoutRect.Y).Concat(DrawingPresentation.GetTransform(current));
            if (!step.IsIdentity) toRoot = toRoot.Concat(step.Inverse());
        }
        return result;
    }

    /// <summary>Exact point visibility in root DIP. Rectangular visual bounds are conservative;
    /// geometry holes and ancestor clips are checked here, including render transforms.</summary>
    public static bool ContainsPoint(IDrawingElement root, IDrawingElement element, Point rootPoint)
    {
        using var presentation = DrawingPresentationScope.Enter();
        if (!Contains(root, element) || !Finite(rootPoint.X) || !Finite(rootPoint.Y)) return false;
        Point point;
        if (!HasProjection(root, element)) point = TransformToRoot(root, element).Inverse().TransformPoint(rootPoint);
        else if (ProjectedToLocal(root, element, rootPoint) is { } projected) point = projected;
        else return false;
        if (!new Rect(0, 0, element.LayoutRect.Width, element.LayoutRect.Height).Contains(point.X, point.Y)) return false;
        if (element is IDrawingHitTestElement precise && !precise.ContainsPoint(point)) return false;
        for (IDrawingElement? current = element; current != null; current = current.VisualParent)
        {
            if (current is IDrawingPresentationClip { PresentationClip: { } clip } && !clip.Contains(point.X, point.Y)) return false;
            if (current is IDrawingGeometryClip mask && !mask.ContainsClipPoint(point)) return false;
            if ((current.ClipToBounds || ReferenceEquals(current, root)) &&
                !new Rect(0, 0, current.LayoutRect.Width, current.LayoutRect.Height).Contains(point.X, point.Y)) return false;
            if (ReferenceEquals(current, root)) return true;
            if (!DrawingPresentation.TryToParent(current, point, out point)) return false;
        }
        return false;
    }
    public static Point? ToLocal(IDrawingElement root, IDrawingElement element, Point point)
    {
        using var presentation = DrawingPresentationScope.Enter();
        if (!Contains(root, element)) return null;
        return HasProjection(root, element) ? ProjectedToLocal(root, element, point) : TransformToRoot(root, element).Inverse().TransformPoint(point);
    }
    // —— 3D projection path: only when an element on the chain has a projection (the affine path above stays as is). ——
    private static bool HasProjection(IDrawingElement root, IDrawingElement element)
    {
        for (IDrawingElement? current = element; current != null && !ReferenceEquals(current, root); current = current.VisualParent)
            if (DrawingPresentation.HasProjection(current)) return true;
        return false;
    }
    private static Point? ProjectedToLocal(IDrawingElement root, IDrawingElement element, Point rootPoint)
    {
        var path = new List<IDrawingElement>();
        for (IDrawingElement? current = element; current != null && !ReferenceEquals(current, root); current = current.VisualParent) path.Add(current);
        var rootTransform = DrawingPresentation.GetTransform(root);
        var point = rootTransform.IsIdentity ? rootPoint : rootTransform.Inverse().TransformPoint(rootPoint);
        for (var index = path.Count - 1; index >= 0; index--)
        {
            var current = path[index];
            if (!DrawingPresentation.TryFromTransformed(current, new Point(point.X - current.LayoutRect.X, point.Y - current.LayoutRect.Y), out point)) return null;
        }
        return point;
    }
    private static Point? ProjectedToRoot(IDrawingElement root, IDrawingElement from, Point point)
    {
        for (IDrawingElement? current = from; current != null && !ReferenceEquals(current, root); current = current.VisualParent)
            if (!DrawingPresentation.TryToParent(current, point, out point)) return null;
        return DrawingPresentation.GetTransform(root).TransformPoint(point);
    }
    private static Rect? ProjectedRect(IDrawingElement root, IDrawingElement from, Rect rect)
    {
        if (ProjectedToRoot(root, from, new Point(rect.Left, rect.Top)) is not { } a || ProjectedToRoot(root, from, new Point(rect.Right, rect.Top)) is not { } b ||
            ProjectedToRoot(root, from, new Point(rect.Left, rect.Bottom)) is not { } c || ProjectedToRoot(root, from, new Point(rect.Right, rect.Bottom)) is not { } d) return null;
        var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)); var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        return new Rect(left, top, Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)) - left, Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y)) - top);
    }
    private static Rect? ProjectedBounds(IDrawingElement root, IDrawingElement element, Rect localRect)
    {
        if (ProjectedRect(root, element, localRect) is not { } result) return null;
        for (IDrawingElement? current = element; current != null; current = current.VisualParent)
        {
            Rect Clip(Rect local) => ProjectedRect(root, current, local) ?? Rect.Zero;
            if (current is IDrawingPresentationClip { PresentationClip: { } clip }) result = Intersect(result, Clip(clip));
            if ((current.ClipToBounds || ReferenceEquals(current, root)) && current.LayoutRect.Width > 0 && current.LayoutRect.Height > 0)
                result = Intersect(result, Clip(new Rect(0, 0, current.LayoutRect.Width, current.LayoutRect.Height)));
            if (current is IDrawingGeometryClip { Clip: { } geometry })
                result = Intersect(result, geometry.Bounds is { IsEmpty: false } bounds ? Clip(bounds) : Rect.Zero);
            if (ReferenceEquals(current, root)) break;
        }
        return result;
    }

    private static DrawingTransform TransformToRoot(IDrawingElement root, IDrawingElement element)
    {
        var result = DrawingTransform.Identity;
        for (IDrawingElement? current = element; current != null && !ReferenceEquals(current, root); current = current.VisualParent)
            result = DrawingTransform.Translation(current.LayoutRect.X, current.LayoutRect.Y)
                .Concat(DrawingPresentation.GetTransform(current)).Concat(result);
        return DrawingPresentation.GetTransform(root).Concat(result);
    }
    private static Rect Enclosing(DrawingTransform transform, Rect rect)
    {
        var a = transform.TransformPoint(new Point(rect.Left, rect.Top)); var b = transform.TransformPoint(new Point(rect.Right, rect.Top));
        var c = transform.TransformPoint(new Point(rect.Left, rect.Bottom)); var d = transform.TransformPoint(new Point(rect.Right, rect.Bottom));
        var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)); var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        return new Rect(left, top, Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)) - left,
            Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y)) - top);
    }
    private static Rect Intersect(Rect a, Rect b)
    {
        if (a.IsEmpty || b.IsEmpty) return Rect.Zero;
        var x = Math.Max(a.Left, b.Left); var y = Math.Max(a.Top, b.Top);
        return new Rect(x, y, Math.Max(0, Math.Min(a.Right, b.Right) - x), Math.Max(0, Math.Min(a.Bottom, b.Bottom) - y));
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
