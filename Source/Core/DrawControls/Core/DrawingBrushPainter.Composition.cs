using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

// Brush.Opacity / Transform / TransformOrigin (see DrawingBrushComposition): exact folds draw through the ordinary
// entries with the resolved brush; a residual opacity becomes an opacity layer and a residual transform clips to the
// shape, pushes the transform and fills the inverse-transformed bounds (the brush keeps the shape's bounds as its frame).
internal static partial class DrawingBrushPainter
{
    private static void FillComposed(IDrawingContext context, DrawingPath? path, Rect bounds, CornerRadius corners, Brush brush, DrawingFillRule fillRule)
    {
        brush = DrawingBrushComposition.Resolve(brush, bounds, out var opacity, out var transform);
        if (opacity == 1 && transform is null)
        {
            if (path is not null) FillPath(context, path, bounds, brush, fillRule);
            else if (corners.Equals(default(CornerRadius))) FillRectangle(context, bounds, brush);
            else FillRoundedRectangle(context, bounds, corners, brush);
            return;
        }
        path ??= DrawingRoundedRectangle.GetPath(bounds, corners);
        using var state = context.Save();
        var layer = opacity == 1 ? null : context is IBoundedOpacityLayerDrawingContext bounded ? bounded.PushOpacity(opacity, bounds)
            : context is IOpacityLayerDrawingContext layers ? layers.PushOpacity(opacity) : null;
        try
        {
            if (transform is not { } m || context is not IPathClipDrawingContext clip) { FillPathCore(context, path, bounds, brush, fillRule); return; }
            clip.ClipPath(path, fillRule);
            context.ConcatTransform(m);
            DrawingTransform inverse;
            try { inverse = m.Inverse(); } catch (ArgumentOutOfRangeException) { return; } // a singular brush transform paints nothing
            var covered = Cover(inverse, path.Bounds is { IsEmpty: false } shape ? shape : bounds);
            FillPathCore(context, DrawingRoundedRectangle.GetPath(covered, default), bounds, brush, DrawingFillRule.NonZero);
        }
        finally { layer?.Dispose(); }
    }

    private static Rect Cover(DrawingTransform transform, Rect rect)
    {
        var a = transform.TransformPoint(new Point(rect.X, rect.Y)); var b = transform.TransformPoint(new Point(rect.Right, rect.Y));
        var c = transform.TransformPoint(new Point(rect.X, rect.Bottom)); var d = transform.TransformPoint(new Point(rect.Right, rect.Bottom));
        var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)); var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        var right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)); var bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
        return new Rect(left, top, right - left, bottom - top);
    }
}
