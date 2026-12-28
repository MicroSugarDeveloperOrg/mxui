namespace MicroSugar.Mxui.Rendering;

/// <summary>Integer target-pixel rectangle for a bounded raster layer.</summary>
public readonly struct DrawingEffectLayerBounds
{
    public int X { get; }
    public int Y { get; }
    public int Width { get; }
    public int Height { get; }
    public DrawingEffectLayerBounds(int x, int y, int width, int height)
    { X = x; Y = y; Width = width; Height = height; }

    /// <summary>Map local ink bounds through the current drawing transform, with two pixels
    /// of antialiasing tolerance. Unknown or non-representable bounds use the full target.</summary>
    public static DrawingEffectLayerBounds Map(Rect bounds, double m11, double m12,
        double m21, double m22, double tx, double ty, int targetWidth, int targetHeight)
    {
        if (targetWidth <= 0 || targetHeight <= 0) throw new ArgumentOutOfRangeException(nameof(targetWidth));
        if (bounds.Width < 0 || bounds.Height < 0 || !Finite(bounds.Left) || !Finite(bounds.Top) ||
            !Finite(bounds.Right) || !Finite(bounds.Bottom)) throw new ArgumentOutOfRangeException(nameof(bounds));
        var x0 = m11 * bounds.Left + m21 * bounds.Top + tx;
        var y0 = m12 * bounds.Left + m22 * bounds.Top + ty;
        var x1 = m11 * bounds.Right + m21 * bounds.Top + tx;
        var y1 = m12 * bounds.Right + m22 * bounds.Top + ty;
        var x2 = m11 * bounds.Left + m21 * bounds.Bottom + tx;
        var y2 = m12 * bounds.Left + m22 * bounds.Bottom + ty;
        var x3 = m11 * bounds.Right + m21 * bounds.Bottom + tx;
        var y3 = m12 * bounds.Right + m22 * bounds.Bottom + ty;
        var left = Math.Min(Math.Min(x0, x1), Math.Min(x2, x3)) - 2;
        var top = Math.Min(Math.Min(y0, y1), Math.Min(y2, y3)) - 2;
        var right = Math.Max(Math.Max(x0, x1), Math.Max(x2, x3)) + 2;
        var bottom = Math.Max(Math.Max(y0, y1), Math.Max(y2, y3)) + 2;
        if (!Finite(left) || !Finite(top) || !Finite(right) || !Finite(bottom))
            return new DrawingEffectLayerBounds(0, 0, targetWidth, targetHeight);
        var x = (int)Math.Floor(Math.Max(0, Math.Min(targetWidth, left)));
        var y = (int)Math.Floor(Math.Max(0, Math.Min(targetHeight, top)));
        var r = (int)Math.Ceiling(Math.Max(0, Math.Min(targetWidth, right)));
        var b = (int)Math.Ceiling(Math.Max(0, Math.Min(targetHeight, bottom)));
        if (r <= x || b <= y) return new DrawingEffectLayerBounds(0, 0, 1, 1);
        return new DrawingEffectLayerBounds(x, y, r - x, b - y);
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
