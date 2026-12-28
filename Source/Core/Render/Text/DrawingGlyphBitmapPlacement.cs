namespace MicroSugar.Mxui.Rendering;

// Avoid filtering an already antialiased glyph bitmap a second time. Only fit
// translation at the rasterizer's native physical pitch. Caret/layout metrics
// remain logical and transforms that scale, rotate or skew keep their positions.
internal static class DrawingGlyphBitmapPlacement
{
    // Columns measure physical stretch along each logical axis. The correlation
    // factor covers skew as well, so no direction is magnified beyond mask pitch.
    // Keep native DPI unchanged; bucket extra magnification upwards by 1/8.
    internal static (double X, double Y) RasterScale(DrawingTransform matrix, double dpiX, double dpiY)
    {
        var x = Math.Sqrt(matrix.M11 * matrix.M11 + matrix.M12 * matrix.M12);
        var y = Math.Sqrt(matrix.M21 * matrix.M21 + matrix.M22 * matrix.M22);
        var correlation = Math.Abs((matrix.M11 / x) * (matrix.M21 / y) + (matrix.M12 / x) * (matrix.M22 / y));
        var shear = Math.Sqrt(1 + Math.Min(1, correlation));
        return (Bucket(x * shear, dpiX), Bucket(y * shear, dpiY));
    }
    private static double Bucket(double value, double dpi)
    {
        if ((double.IsNaN(value) || double.IsInfinity(value)) || !(value > 0) || (double.IsNaN(dpi) || double.IsInfinity(dpi)) || !(dpi > 0))
            throw new ArgumentOutOfRangeException(nameof(value), "Invalid glyph raster scale.");
        return value <= dpi * 1.000001 ? dpi : Math.Ceiling(value * 8) / 8;
    }
    internal static Point Fit(Point origin, DrawingTransform matrix, double scaleX, double scaleY)
    {
        if (Math.Abs(matrix.M11 - scaleX) > scaleX * 0.000001 ||
            Math.Abs(matrix.M22 - scaleY) > scaleY * 0.000001 || matrix.M12 != 0 || matrix.M21 != 0)
            return origin;
        return new Point((Math.Floor(matrix.M11 * origin.X + matrix.OffsetX + 0.5) - matrix.OffsetX) / matrix.M11,
            (Math.Floor(matrix.M22 * origin.Y + matrix.OffsetY + 0.5) - matrix.OffsetY) / matrix.M22);
    }
}
