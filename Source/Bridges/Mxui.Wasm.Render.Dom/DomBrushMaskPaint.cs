using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

// SVG alpha images keep arbitrary gradient endpoints, elliptical focal gradients and affine brush transforms exact.
// Only immutable brush values are cached, with one size per brush; no presented canvas or bitmap readback is involved.
internal static class DomBrushMaskPaint
{
    private sealed class Paint(Rect bounds, string image) { internal readonly Rect Bounds = bounds; internal readonly string Image = image; }
    private sealed class Entry { internal Paint? Value; }
    private static readonly ConditionalWeakTable<Brush, Entry> Cache = new();

    internal static bool TryCreate(Brush brush, Rect bounds, out string image)
    {
        image = "";
        if (Finite(bounds.Width) && Finite(bounds.Height)) brush = MicroSugar.Mxui.Media.GradientSpread.Normalize(brush, bounds.Size); // standard SpreadMethod
        if (brush is not (SolidColorBrush or LinearGradientBrush or RadialGradientBrush) || bounds.IsEmpty ||
            !Finite(bounds.X) || !Finite(bounds.Y) || !Finite(bounds.Width) || !Finite(bounds.Height)) return false;
        var entry = Cache.GetValue(brush, static _ => new Entry());
        if (entry.Value is { } current && current.Bounds.Equals(bounds)) { image = current.Image; return true; }
        var svg = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" preserveAspectRatio=\"none\" viewBox=\"");
        svg.Append(N(bounds.X)).Append(' ').Append(N(bounds.Y)).Append(' ').Append(N(bounds.Width)).Append(' ').Append(N(bounds.Height)).Append("\">");
        string fill;
        if (brush is SolidColorBrush solid)
        {
            fill = "white";
            WriteRect(svg, bounds, fill, Alpha(solid.Color, brush.Opacity));
        }
        else
        {
            var transform = brush.Transform;
            transform.Validate();
            var origin = brush.TransformOrigin;
            double ox = bounds.X + origin.X * (origin.Unit == RelativeUnit.Relative ? bounds.Width : 1),
                oy = bounds.Y + origin.Y * (origin.Unit == RelativeUnit.Relative ? bounds.Height : 1);
            transform = DrawingTransform.Translation(ox, oy).Concat(transform).Concat(DrawingTransform.Translation(-ox, -oy));
            svg.Append("<defs>");
            IReadOnlyList<GradientStop> stops;
            string tag;
            if (brush is LinearGradientBrush linear)
            {
                tag = "linearGradient"; stops = linear.GradientStops;
                svg.Append("<linearGradient id=\"m\" gradientUnits=\"userSpaceOnUse\" x1=\"").Append(N(bounds.X + linear.StartPoint.X * bounds.Width))
                    .Append("\" y1=\"").Append(N(bounds.Y + linear.StartPoint.Y * bounds.Height))
                    .Append("\" x2=\"").Append(N(bounds.X + linear.EndPoint.X * bounds.Width))
                    .Append("\" y2=\"").Append(N(bounds.Y + linear.EndPoint.Y * bounds.Height));
            }
            else
            {
                var radial = (RadialGradientBrush)brush; tag = "radialGradient"; stops = radial.GradientStops;
                double rx = radial.RadiusX * bounds.Width, ry = radial.RadiusY * bounds.Height;
                transform = transform.Concat(DrawingTransform.Translation(bounds.X + radial.Center.X * bounds.Width, bounds.Y + radial.Center.Y * bounds.Height))
                    .Concat(DrawingTransform.Scaling(rx, ry));
                svg.Append("<radialGradient id=\"m\" gradientUnits=\"userSpaceOnUse\" cx=\"0\" cy=\"0\" r=\"1\" fx=\"")
                    .Append(N((radial.Origin.X - radial.Center.X) / radial.RadiusX)).Append("\" fy=\"")
                    .Append(N((radial.Origin.Y - radial.Center.Y) / radial.RadiusY));
            }
            svg.Append("\" gradientTransform=\"matrix(").Append(N(transform.M11)).Append(' ').Append(N(transform.M12)).Append(' ')
                .Append(N(transform.M21)).Append(' ').Append(N(transform.M22)).Append(' ').Append(N(transform.OffsetX)).Append(' ')
                .Append(N(transform.OffsetY)).Append(")\">");
            foreach (var stop in stops)
                svg.Append("<stop offset=\"").Append(N(stop.Offset)).Append("\" stop-color=\"white\" stop-opacity=\"").Append(N(Alpha(stop.Color, brush.Opacity))).Append("\"/>");
            svg.Append("</").Append(tag).Append("></defs>");
            WriteRect(svg, bounds, "url(#m)", 1);
        }
        svg.Append("</svg>");
        image = "url(\"data:image/svg+xml," + Uri.EscapeDataString(svg.ToString()) + "\")";
        entry.Value = new Paint(bounds, image);
        return true;
    }
    private static void WriteRect(StringBuilder svg, Rect bounds, string fill, double opacity)
        => svg.Append("<rect x=\"").Append(N(bounds.X)).Append("\" y=\"").Append(N(bounds.Y)).Append("\" width=\"")
            .Append(N(bounds.Width)).Append("\" height=\"").Append(N(bounds.Height)).Append("\" fill=\"").Append(fill)
            .Append("\" fill-opacity=\"").Append(N(opacity)).Append("\"/>");
    private static double Alpha(Color color, double opacity) => Math.Round(color.A * opacity) / 255d;
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static string N(double value) => Finite(value) ? value.ToString("R", CultureInfo.InvariantCulture) : throw new ArgumentOutOfRangeException(nameof(value));
}
