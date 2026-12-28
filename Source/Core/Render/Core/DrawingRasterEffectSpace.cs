namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Maps raster effect parameters from element space to device pixels.
/// </summary>
/// <remarks>
/// <para>Blur and drop shadow parameters belong to the element's content, as in WPF, Avalonia, CSS
/// <c>filter</c> and SVG filters: a scale transform enlarges the blur and the shadow offset, and a
/// rotation turns the shadow direction. Backends that filter a captured device-pixel layer pass the
/// linear part of the current local-to-device transform (which already includes the surface DPI
/// scale) and use the results instead of multiplying by the DPI scale alone.</para>
/// <para>The matrix follows the row-vector convention used by <c>Matrix3x2</c>, GDI+ and
/// <c>DrawingTransform</c>: a point (x, y) maps to (x·m11 + y·m21, x·m12 + y·m22).</para>
/// <para>An element-space Gaussian of deviation σ becomes a device-space Gaussian whose covariance is
/// σ²·A·Aᵀ. Its axis-aligned deviations are returned. They are exact for translation, uniform or
/// axis-aligned scale and rotation with uniform scale; under a rotated non-uniform scale or a skew the
/// correlation between the axes is dropped.</para>
/// </remarks>
internal static class DrawingRasterEffectSpace
{
    /// <summary>Device-pixel deviations of an element-space blur.</summary>
    internal static (double X, double Y) Sigma(double sigma, double m11, double m12, double m21, double m22)
    {
        Validate(m11, m12, m21, m22);
        return (sigma * Math.Sqrt(m11 * m11 + m21 * m21), sigma * Math.Sqrt(m12 * m12 + m22 * m22));
    }

    /// <summary>Device-pixel displacement of an element-space shadow offset.</summary>
    internal static (double X, double Y) Offset(double offsetX, double offsetY,
        double m11, double m12, double m21, double m22)
    {
        Validate(m11, m12, m21, m22);
        return (offsetX * m11 + offsetY * m21, offsetX * m12 + offsetY * m22);
    }

    /// <summary>Device-pixel shadow offset rounded to whole pixels, as the CPU kernels require.</summary>
    internal static (int X, int Y) PixelOffset(double offsetX, double offsetY,
        double m11, double m12, double m21, double m22)
    {
        var (x, y) = Offset(offsetX, offsetY, m11, m12, m21, m22);
        return (checked((int)Math.Round(x)), checked((int)Math.Round(y)));
    }

    private static void Validate(double m11, double m12, double m21, double m22)
    {
        if (!Finite(m11) || !Finite(m12) || !Finite(m21) || !Finite(m22))
            throw new ArgumentOutOfRangeException(nameof(m11), "The effect transform must be finite.");
    }

    // Mxui.Render also targets netstandard2.0, which has no double.IsFinite.
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
