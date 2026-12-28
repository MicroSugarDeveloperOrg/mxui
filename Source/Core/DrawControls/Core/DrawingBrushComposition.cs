using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Resolves the standard Brush.Opacity / Transform / TransformOrigin into brushes every backend already draws, so no
/// backend changes are needed. Exact folds: opacity into solid colors and gradient stops; any affine transform into a
/// linear gradient's end points; scale / translation (and similarity on a circle) into a radial gradient's geometry.
/// What cannot be folded is returned as a residual: image opacity (an opacity layer) and the remaining transform
/// (clip to the shape, push the transform, fill the inverse-transformed bounds).
/// Plain brushes (the common case) return immediately without allocation.
/// </summary>
internal static class DrawingBrushComposition
{
    internal static Brush Resolve(Brush brush, Rect bounds, out double residualOpacity, out DrawingTransform? residualTransform)
    {
        residualOpacity = 1; residualTransform = null;
        if (!brush.HasComposition || bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0) return brush;
        var opacity = brush.Opacity;
        var transform = Absolute(brush, bounds);
        switch (brush)
        {
            case SolidColorBrush solid:
                // A transform does not change a uniform fill.
                return new SolidColorBrush(Fade(solid.Color, opacity));
            case LinearGradientBrush linear:
            {
                var (start, end) = (ToAbsolute(linear.StartPoint, bounds), ToAbsolute(linear.EndPoint, bounds));
                if (transform is { } m && !TryTransformLinear(m, ref start, ref end)) { residualTransform = m; start = ToAbsolute(linear.StartPoint, bounds); end = ToAbsolute(linear.EndPoint, bounds); }
                return new LinearGradientBrush(ToRelative(start, bounds), ToRelative(end, bounds), Stops(linear.GradientStops, opacity));
            }
            case RadialGradientBrush radial:
            {
                var center = ToAbsolute(radial.Center, bounds); var origin = ToAbsolute(radial.Origin, bounds);
                double rx = radial.RadiusX * bounds.Width, ry = radial.RadiusY * bounds.Height;
                if (transform is { } m)
                {
                    if (m.M12 == 0 && m.M21 == 0) { rx *= Math.Abs(m.M11); ry *= Math.Abs(m.M22); }
                    else if (Math.Abs(rx - ry) < 1e-9 && m.M11 == m.M22 && m.M12 == -m.M21) { var scale = Math.Sqrt(m.M11 * m.M11 + m.M12 * m.M12); rx *= scale; ry *= scale; }
                    else { residualTransform = m; m = DrawingTransform.Identity; }
                    center = m.TransformPoint(center); origin = m.TransformPoint(origin);
                }
                if (!(rx > 0) || !(ry > 0)) return new SolidColorBrush(Fade(radial.GradientStops[radial.GradientStops.Count - 1].Color, opacity));
                return new RadialGradientBrush(ToRelative(center, bounds), rx / bounds.Width, ry / bounds.Height, ToRelative(origin, bounds), Stops(radial.GradientStops, opacity));
            }
            default:
                // Image and other brushes keep their content; opacity and transform are applied around the fill.
                residualOpacity = opacity; residualTransform = transform;
                return brush;
        }
    }

    /// <summary>The brush transform in absolute coordinates (about TransformOrigin), or null when it is the identity.</summary>
    private static DrawingTransform? Absolute(Brush brush, Rect bounds)
    {
        if (brush.Transform.IsIdentity) return null;
        var origin = brush.TransformOrigin;
        var ox = origin.Unit == RelativeUnit.Relative ? bounds.X + origin.X * bounds.Width : bounds.X + origin.X;
        var oy = origin.Unit == RelativeUnit.Relative ? bounds.Y + origin.Y * bounds.Height : bounds.Y + origin.Y;
        return DrawingTransform.Translation(ox, oy).Concat(brush.Transform).Concat(DrawingTransform.Translation(-ox, -oy));
    }

    /// <summary>A linear gradient stays linear under an affine map: t'(p) = t(M⁻¹p) has gradient Jᵀd / |d|².</summary>
    private static bool TryTransformLinear(DrawingTransform m, ref Point start, ref Point end)
    {
        DrawingTransform inverse;
        try { inverse = m.Inverse(); } catch (ArgumentOutOfRangeException) { return false; }
        double dx = end.X - start.X, dy = end.Y - start.Y, length = dx * dx + dy * dy;
        if (!(length > 0)) return false;
        var gx = (inverse.M11 * dx + inverse.M12 * dy) / length;
        var gy = (inverse.M21 * dx + inverse.M22 * dy) / length;
        var g2 = gx * gx + gy * gy;
        if (!(g2 > 0) || double.IsInfinity(g2)) return false;
        start = m.TransformPoint(start);
        end = new Point(start.X + gx / g2, start.Y + gy / g2);
        return true;
    }

    private static Point ToAbsolute(Point relative, Rect bounds) => new(bounds.X + relative.X * bounds.Width, bounds.Y + relative.Y * bounds.Height);
    private static Point ToRelative(Point absolute, Rect bounds) => new((absolute.X - bounds.X) / bounds.Width, (absolute.Y - bounds.Y) / bounds.Height);
    private static Color Fade(Color color, double opacity) => opacity == 1 ? color : Color.FromArgb((byte)Math.Round(color.A * opacity), color.R, color.G, color.B);
    private static GradientStop[] Stops(IReadOnlyList<GradientStop> stops, double opacity)
    {
        var result = new GradientStop[stops.Count];
        for (var i = 0; i < result.Length; i++) result[i] = new GradientStop(stops[i].Offset, Fade(stops[i].Color, opacity));
        return result;
    }
}
