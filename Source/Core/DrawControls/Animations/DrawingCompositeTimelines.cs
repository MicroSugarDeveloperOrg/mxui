using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Interpolates affine coefficients; paths crossing a singular matrix are rejected.</summary>
public sealed class DrawingTransformTimeline
{
    private readonly DrawingDoubleTimeline _progress;
    public DrawingTransform From { get; }
    public DrawingTransform To { get; }
    public TimeSpan TotalDuration => _progress.TotalDuration;
    public bool IsInfinite => _progress.IsInfinite;
    public TimeSpan Delay => _progress.Delay;

    public DrawingTransformTimeline(DrawingTransform from, DrawingTransform to, TimeSpan duration,
        TimeSpan delay = default, int repeatCount = 1, bool autoReverse = false,
        DrawingEasing easing = DrawingEasing.Linear, IAnimationEasing? easingFunction = null, bool iterationsPerLeg = false, bool reverseDirection = false)
    {
        from.Inverse(); to.Inverse();
        From = from; To = to;
        _progress = new DrawingDoubleTimeline(0, 1, duration, delay, repeatCount, autoReverse, easing, easingFunction, iterationsPerLeg, reverseDirection);
        // det((1-t)A+tB) is quadratic. Its extrema over [0,1] must retain the
        // endpoint sign, otherwise a frame could hit an irreversible matrix.
        var d11 = to.M11 - from.M11; var d12 = to.M12 - from.M12;
        var d21 = to.M21 - from.M21; var d22 = to.M22 - from.M22;
        var c0 = from.M11 * from.M22 - from.M12 * from.M21;
        var c1 = from.M11 * d22 + d11 * from.M22 - from.M12 * d21 - d12 * from.M21;
        var c2 = d11 * d22 - d12 * d21;
        if (!Finite(d11) || !Finite(d12) || !Finite(d21) || !Finite(d22) ||
            !Finite(to.OffsetX - from.OffsetX) || !Finite(to.OffsetY - from.OffsetY) ||
            !Finite(c0) || !Finite(c1) || !Finite(c2))
            throw new ArgumentOutOfRangeException(nameof(to));
        var end = c0 + c1 + c2;
        if (!SameSign(c0, end)) throw new ArgumentOutOfRangeException(nameof(to));
        if (c2 != 0)
        {
            var vertex = -c1 / (2 * c2);
            if (vertex is > 0 and < 1)
            {
                var determinant = c0 + vertex * (c1 + vertex * c2);
                if (!SameSign(c0, determinant)) throw new ArgumentOutOfRangeException(nameof(to));
                Interpolate(vertex).Inverse();
            }
        }
    }

    public DrawingTransform Evaluate(TimeSpan elapsed) => Interpolate(_progress.Evaluate(elapsed));

    private DrawingTransform Interpolate(double t)
    {
        if (t <= 0) return From;
        if (t >= 1) return To;
        double Lerp(double a, double b) => a + (b - a) * t;
        return new DrawingTransform(Lerp(From.M11, To.M11), Lerp(From.M12, To.M12),
            Lerp(From.M21, To.M21), Lerp(From.M22, To.M22),
            Lerp(From.OffsetX, To.OffsetX), Lerp(From.OffsetY, To.OffsetY));
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static bool SameSign(double a, double b) => Finite(b) && b != 0 && Math.Sign(a) == Math.Sign(b);
}

/// <summary>Interpolates straight-alpha sRGB byte channels with midpoint rounding away from zero.</summary>
public sealed class DrawingColorTimeline
{
    private readonly DrawingDoubleTimeline _progress;
    public Color From { get; }
    public Color To { get; }
    public TimeSpan TotalDuration => _progress.TotalDuration;
    public bool IsInfinite => _progress.IsInfinite;
    public TimeSpan Delay => _progress.Delay;
    public DrawingColorTimeline(Color from, Color to, TimeSpan duration,
        TimeSpan delay = default, int repeatCount = 1, bool autoReverse = false,
        DrawingEasing easing = DrawingEasing.Linear, IAnimationEasing? easingFunction = null, bool iterationsPerLeg = false, bool reverseDirection = false)
    {
        From = from; To = to;
        _progress = new DrawingDoubleTimeline(0, 1, duration, delay, repeatCount, autoReverse, easing, easingFunction, iterationsPerLeg, reverseDirection);
    }
    public Color Evaluate(TimeSpan elapsed)
    {
        var t = _progress.Evaluate(elapsed);
        if (t <= 0) return From;
        if (t >= 1) return To;
        byte Lerp(byte a, byte b) => (byte)Math.Round(a + (b - a) * t, MidpointRounding.AwayFromZero);
        return Color.FromArgb(Lerp(From.A, To.A), Lerp(From.R, To.R),
            Lerp(From.G, To.G), Lerp(From.B, To.B));
    }
}
