using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Conservative local ink bounds. Unknown unbounded drawing returns false.</summary>
internal static class DrawingEffectBounds
{
    private static readonly DrawingEffectRegistry DefaultHandlers = BuiltInDrawingEffectHandlers.Create();
    public static bool TryCalculate(IDrawingElement element, out Rect bounds)
        => TryCalculate(element, DefaultHandlers, out bounds);

    public static bool TryCalculate(IDrawingElement element, DrawingEffectRegistry handlers, out Rect bounds)
    {
        if (!TryCalculateSource(element, handlers, out bounds)) return false;
        // A 3D projection maps the clipped output of the element (its own coordinates) through the homography.
        if (bounds.IsEmpty || DrawingPresentation.GetProjection(element) is not { } projection) return true;
        return projection.TryTransformBounds(bounds, out bounds);
    }

    /// <summary>Bounds before the element's own 3D projection (the captured source of a projection layer).</summary>
    internal static bool TryCalculateSource(IDrawingElement element, DrawingEffectRegistry handlers, out Rect bounds)
    {
        bounds = default;
        if (element.IsDisposed || !element.IsVisible) return true;
        var local = new Rect(0, 0, element.LayoutRect.Width, element.LayoutRect.Height);
        var geometryBounds = (element as IDrawingGeometryClip)?.Clip is { } geometry ? geometry.Bounds ?? Rect.Zero : (Rect?)null;
        Rect? result = element.ClipToBounds ? local : (element as IDrawingInkBounds)?.LocalInkBounds ?? geometryBounds;
        if (result is null) return false;
        if (element is IDrawingContainer container)
        {
            foreach (var child in container.Children)
            {
                if (!ReferenceEquals(child.VisualParent, element)) continue;
                if (!TryCalculate(child, handlers, out var childBounds))
                {
                    // An explicit output clip bounds even a foreign unbounded child/effect.
                    if (geometryBounds is not { } knownClip)
                    { if (!element.ClipToBounds) return false; bounds = local; return true; }
                    bounds = element.ClipToBounds ? Intersect(knownClip, local) : knownClip;
                    return true;
                }
                if (childBounds.IsEmpty) continue;
                var transform = DrawingTransform.Translation(child.LayoutRect.X, child.LayoutRect.Y);
                transform = transform.Concat(DrawingPresentation.GetTransform(child));
                result = Union(result.Value, Transform(transform, childBounds));
            }
        }
        if (element is IDrawingEffectState effects)
            for (var i = effects.Effects.Count - 1; i >= 0; i--)
            {
                var effect = effects.Effects[i];
                if (!handlers.TryGet(effect, out var handler) ||
                    !handler.TryExpandBounds(effect, result.Value, out var expanded)) return false;
                result = expanded;
            }
        if (element.ClipToBounds) result = Intersect(result.Value, local);
        if (geometryBounds is { } finalGeometryBounds) result = Intersect(result.Value, finalGeometryBounds);
        bounds = result.Value;
        return true;
    }

    internal static Rect Inflate(Rect bounds, double pad)
        => bounds.IsEmpty ? bounds : new(bounds.X - pad, bounds.Y - pad,
            bounds.Width + 2 * pad, bounds.Height + 2 * pad);
    internal static Rect Transform(DrawingTransform t, Rect r)
    {
        var a = t.TransformPoint(new Point(r.Left, r.Top));
        var b = t.TransformPoint(new Point(r.Right, r.Top));
        var c = t.TransformPoint(new Point(r.Left, r.Bottom));
        var d = t.TransformPoint(new Point(r.Right, r.Bottom));
        var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
        var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        var right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
        var bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
        return new Rect(left, top, right - left, bottom - top);
    }
    internal static Rect Union(Rect a, Rect b)
    {
        if (a.IsEmpty) return b;
        if (b.IsEmpty) return a;
        var left = Math.Min(a.Left, b.Left); var top = Math.Min(a.Top, b.Top);
        return new Rect(left, top, Math.Max(a.Right, b.Right) - left,
            Math.Max(a.Bottom, b.Bottom) - top);
    }
    internal static Rect Intersect(Rect a, Rect b)
    {
        var left = Math.Max(a.Left, b.Left); var top = Math.Max(a.Top, b.Top);
        var right = Math.Min(a.Right, b.Right); var bottom = Math.Min(a.Bottom, b.Bottom);
        return right > left && bottom > top ? new Rect(left, top, right - left, bottom - top) : Rect.Zero;
    }
}
