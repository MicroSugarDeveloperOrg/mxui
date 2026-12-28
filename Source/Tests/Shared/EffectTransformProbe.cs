namespace MicroSugar.Mxui.Rendering.Tests;

/// <summary>Blur measurement shared by the backend contract tests: the 10%–90% width of a blurred
/// edge. For a step edge blurred by a Gaussian of deviation σ the width is 2·1.2816·σ.</summary>
internal static class EffectTransformProbe
{
    internal const double TenToNinety = 2 * 1.2815515655446004;

    /// <summary>Width of the left edge along row <paramref name="y"/> and of the top edge along
    /// column <paramref name="x"/>, measured inward from the surface border to the center pixel.</summary>
    internal static (double Horizontal, double Vertical) EdgeWidths(Func<int, int, byte> alpha, int x, int y)
    {
        var peak = alpha(x, y);
        if (peak < 200) throw new InvalidOperationException($"The center pixel is not covered (alpha {peak}).");
        return (Width(i => alpha(i, y), x, peak), Width(i => alpha(x, i), y, peak));
    }

    private static double Width(Func<int, byte> sample, int center, byte peak)
        => Crossing(sample, center, peak * .9) - Crossing(sample, center, peak * .1);

    private static double Crossing(Func<int, byte> sample, int center, double level)
    {
        for (var i = 1; i <= center; i++)
        {
            double previous = sample(i - 1), current = sample(i);
            if (current >= level && previous < level) return i - 1 + (level - previous) / (current - previous);
        }
        throw new InvalidOperationException($"No crossing of alpha {level:0.#} before {center}.");
    }

    /// <summary>The element transform used by the tests: scale, then rotate (degrees).</summary>
    internal static DrawingTransform ScaleThenRotate(double scaleX, double scaleY, double degrees)
    {
        var r = degrees * Math.PI / 180;
        var (c, s) = (Math.Round(Math.Cos(r), 12), Math.Round(Math.Sin(r), 12));
        return new DrawingTransform(scaleX * c, scaleX * s, -scaleY * s, scaleY * c, 0, 0);
    }
}
