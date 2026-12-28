namespace MicroSugar.Mxui.Rendering;

internal static class DrawingPathValidation
{
    public static void Stroke(DrawingPath path, DrawingStrokeStyle style)
    {
        if (style is null) throw new ArgumentNullException(nameof(style));
        Stroke(path, style.Width);
    }
    public static void Fill(DrawingPath path, DrawingFillRule fillRule)
    {
        if (path is null) throw new ArgumentNullException(nameof(path));
        if (fillRule != DrawingFillRule.NonZero && fillRule != DrawingFillRule.EvenOdd)
            throw new ArgumentOutOfRangeException(nameof(fillRule));
    }
    public static void Stroke(DrawingPath path, double width)
    {
        if (path is null) throw new ArgumentNullException(nameof(path));
        if (double.IsNaN(width) || double.IsInfinity(width) || width <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));
    }
}
