namespace MicroSugar.Mxui.Rendering;

[MicroSugar.Mxui.Markup.XamlValue("line-cap")]
public enum DrawingLineCap { Flat, Round, Square }
[MicroSugar.Mxui.Markup.XamlValue("line-join")]
public enum DrawingLineJoin { Round, Bevel, Miter }

/// <summary>Immutable centered stroke. Width, dash lengths and offset are in logical pixels.
/// Cap applies to each open painted run, including dash ends. Miter joins fall back
/// to bevel when their tip exceeds MiterLimit times the half-width.</summary>
public sealed class DrawingStrokeStyle
{
    public double Width { get; }
    public DrawingLineCap Cap { get; }
    public DrawingLineJoin Join { get; }
    public double MiterLimit { get; }
    public IReadOnlyList<double> DashPattern { get; }
    /// <summary>Distance into the dash cycle at each figure's start, normalized to [0, period).
    /// Positive values advance into the pattern. Solid strokes have offset zero.</summary>
    public double DashOffset { get; }
    public double[] CopyDashPattern()
    {
        var copy = new double[DashPattern.Count];
        for (var i = 0; i < copy.Length; i++) copy[i] = DashPattern[i];
        return copy;
    }
    // Preserve the original runtime constructor for previously compiled consumers.
    public DrawingStrokeStyle(double width, DrawingLineCap cap, DrawingLineJoin join, double[]? dashPattern, double dashOffset)
        : this(width, cap, join, dashPattern, dashOffset, 4) { }
    public DrawingStrokeStyle(double width = 1, DrawingLineCap cap = DrawingLineCap.Flat,
        DrawingLineJoin join = DrawingLineJoin.Round, double[]? dashPattern = null, double dashOffset = 0,
        double miterLimit = 4)
    {
        if (double.IsNaN(width) || double.IsInfinity(width) || width <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));
        if (cap != DrawingLineCap.Flat && cap != DrawingLineCap.Round && cap != DrawingLineCap.Square)
            throw new ArgumentOutOfRangeException(nameof(cap));
        if (join != DrawingLineJoin.Round && join != DrawingLineJoin.Bevel && join != DrawingLineJoin.Miter)
            throw new ArgumentOutOfRangeException(nameof(join));
        if (double.IsNaN(miterLimit) || double.IsInfinity(miterLimit) || miterLimit < 1)
            throw new ArgumentOutOfRangeException(nameof(miterLimit));
        if (double.IsNaN(dashOffset) || double.IsInfinity(dashOffset))
            throw new ArgumentOutOfRangeException(nameof(dashOffset));
        var count = dashPattern?.Length ?? 0;
        var pattern = new double[checked(count % 2 == 0 ? count : count * 2)];
        double period = 0;
        for (var i = 0; i < pattern.Length; i++)
        {
            var value = dashPattern![i % count];
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0)
                throw new ArgumentOutOfRangeException(nameof(dashPattern));
            pattern[i] = value;
            period += value;
        }
        if (double.IsInfinity(period)) throw new ArgumentOutOfRangeException(nameof(dashPattern));
        var offset = period == 0 ? 0 : dashOffset % period;
        if (offset < 0) offset += period;
        // Rounding can produce period after adding a tiny negative remainder.
        DashOffset = offset >= period ? 0 : offset;
        DashPattern = Array.AsReadOnly(pattern);
        Width = width; Cap = cap; Join = join; MiterLimit = miterLimit;
    }
}
