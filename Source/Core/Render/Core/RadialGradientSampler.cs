using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Exact R1/R2 elliptical focal-gradient sampling in brush-local coordinates.</summary>
public static class RadialGradientSampler
{
    public static Color Sample(RadialGradientBrush brush, Size size, Point point)
    {
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        var p = Validate(brush, size);
        if (!Finite(point.X) || !Finite(point.Y)) throw new ArgumentOutOfRangeException(nameof(point));
        return Sample(p, point, brush.SpreadMethod);
    }

    internal static RadialGradientProjection Validate(RadialGradientBrush brush, Size size)
    {
        if (!Finite(size.Width) || !Finite(size.Height) || size.Width <= 0 || size.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(size));
        var p = RadialGradientProjection.Project(brush, size);
        if (p.RadiusXPx <= 0 || p.RadiusYPx <= 0)
            throw new ArgumentOutOfRangeException(nameof(brush));
        var fx = (p.OriginPx.X - p.CenterPx.X) / p.RadiusXPx;
        var fy = (p.OriginPx.Y - p.CenterPx.Y) / p.RadiusYPx;
        if (!Finite(fx) || !Finite(fy) || fx * fx + fy * fy >= 1)
            throw new NotSupportedException("R2 requires the focal origin strictly inside its ellipse.");
        return p;
    }

    private static Color Sample(RadialGradientProjection p, GradientSpreadMethod spread, Point point) => Sample(p, point, spread);
    private static Color Sample(RadialGradientProjection p, Point point, GradientSpreadMethod spread)
    {
        var fx = (p.OriginPx.X - p.CenterPx.X) / p.RadiusXPx;
        var fy = (p.OriginPx.Y - p.CenterPx.Y) / p.RadiusYPx;
        var dx = (point.X - p.OriginPx.X) / p.RadiusXPx;
        var dy = (point.Y - p.OriginPx.Y) / p.RadiusYPx;
        // Solve |f + d/t| = 1 for positive t. Scaling d avoids overflow for
        // finite coordinates far outside a very small ellipse.
        var scale = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (scale == 0) return LinearGradientSampler.Sample(p.GradientStops, GradientSpread.Map(0, spread));
        if (!Finite(scale)) return LinearGradientSampler.Sample(p.GradientStops, spread == GradientSpreadMethod.Pad ? 1 : 0.5);
        dx /= scale; dy /= scale;
        var dot = fx * dx + fy * dy;
        var interior = 1 - fx * fx - fy * fy;
        var a = dx * dx + dy * dy;
        var root = Math.Sqrt(dot * dot + interior * a);
        var position = scale * (dot < 0 ? a / (root - dot) : (dot + root) / interior);
        return LinearGradientSampler.Sample(p.GradientStops, GradientSpread.Map(position, spread));
    }

    internal static DrawingImage Rasterize(RadialGradientBrush brush, Size size, double scaleX, double scaleY)
        => Rasterize(brush, size, new Rect(0, 0, size.Width, size.Height), scaleX, scaleY);

    internal static DrawingImage Rasterize(RadialGradientBrush brush, Size size, Rect sampleBounds, double scaleX, double scaleY)
    {
        var p = Validate(brush, size);
        if (!Finite(scaleX) || !Finite(scaleY) || scaleX <= 0 || scaleY <= 0)
            throw new ArgumentOutOfRangeException(nameof(scaleX));
        if (!Finite(sampleBounds.X) || !Finite(sampleBounds.Y) || !Finite(sampleBounds.Width) ||
            !Finite(sampleBounds.Height) || !Finite(sampleBounds.Right) || !Finite(sampleBounds.Bottom) || sampleBounds.Width <= 0 || sampleBounds.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleBounds));
        var w = Math.Ceiling(sampleBounds.Width * scaleX);
        var h = Math.Ceiling(sampleBounds.Height * scaleY);
        if (!Finite(w) || !Finite(h) || w > 8192 || h > 8192 || w * h > 4 * 1024 * 1024)
            throw new InvalidOperationException("Focal radial rasterization exceeds the 16 MiB temporary image budget.");
        var width = Math.Max(1, (int)w); var height = Math.Max(1, (int)h);
        var bytes = new byte[checked(width * height * 4)];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var color = Sample(p, brush.SpreadMethod, new Point(sampleBounds.X + (x + .5) * sampleBounds.Width / width,
                sampleBounds.Y + (y + .5) * sampleBounds.Height / height));
            var i = (y * width + x) * 4;
            bytes[i] = color.R; bytes[i + 1] = color.G; bytes[i + 2] = color.B; bytes[i + 3] = color.A;
        }
        return DrawingImage.FromOwnedRgba32(width, height, bytes, isTransient: true);
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
