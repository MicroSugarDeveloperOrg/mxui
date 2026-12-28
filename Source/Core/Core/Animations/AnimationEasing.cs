namespace MicroSugar.Mxui.Animations;

/// <summary>Immutable easing. Curves may overshoot; the sampling API applies its value-domain policy.</summary>
public interface IAnimationEasing { double Ease(double progress); }

public enum QuadraticEasingMode { Linear, EaseIn, EaseOut, EaseInOut }
public sealed class QuadraticEasing : IAnimationEasing
{
    public QuadraticEasingMode Mode { get; }
    public QuadraticEasing(QuadraticEasingMode mode)
    { if (!Enum.IsDefined(typeof(QuadraticEasingMode), mode)) throw new ArgumentOutOfRangeException(nameof(mode)); Mode = mode; }
    public double Ease(double progress) => Mode switch
    {
        QuadraticEasingMode.EaseIn => progress * progress,
        QuadraticEasingMode.EaseOut => 1 - (1 - progress) * (1 - progress),
        QuadraticEasingMode.EaseInOut => progress < .5 ? 2 * progress * progress : 1 - 2 * (1 - progress) * (1 - progress),
        _ => progress
    };
}

public sealed class CubicBezierEasing : IAnimationEasing
{
    public double X1 { get; }
    public double Y1 { get; }
    public double X2 { get; }
    public double Y2 { get; }
    public CubicBezierEasing(double x1, double y1, double x2, double y2)
    {
        if (!Valid(x1) || !Finite(y1) || !Valid(x2) || !Finite(y2)) throw new ArgumentOutOfRangeException(nameof(x1));
        X1 = x1; Y1 = y1; X2 = x2; Y2 = y2;
    }
    private static bool Valid(double v) => !double.IsNaN(v) && v >= 0 && v <= 1;
    private static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    private static double Curve(double t, double a, double b) => 3 * (1 - t) * (1 - t) * t * a + 3 * (1 - t) * t * t * b + t * t * t;
    public double Ease(double progress)
    {
        if (progress <= 0 || progress >= 1) return progress <= 0 ? 0 : 1;
        double low = 0, high = 1;
        // Bounded bisection also handles zero derivatives, unlike a Newton-only solver.
        for (var i = 0; i < 24; i++)
        { var t = (low + high) / 2; if (Curve(t, X1, X2) < progress) low = t; else high = t; }
        return Curve((low + high) / 2, Y1, Y2);
    }
}

public sealed class SpringEasing : IAnimationEasing
{
    public double Frequency { get; }
    public double Damping { get; }
    public SpringEasing(double frequency = 3, double damping = 6)
    {
        if (double.IsNaN(frequency) || double.IsInfinity(frequency) || frequency <= 0 || frequency > 100 ||
            double.IsNaN(damping) || double.IsInfinity(damping) || damping <= 0 || damping > 100)
            throw new ArgumentOutOfRangeException(nameof(frequency));
        Frequency = frequency; Damping = damping;
    }
    public double Ease(double progress)
    {
        if (progress <= 0 || progress >= 1) return progress <= 0 ? 0 : 1;
        return Math.Max(0, Math.Min(1, 1 - Math.Exp(-Damping * progress) * Math.Cos(2 * Math.PI * Frequency * progress)));
    }
}

public sealed class StepsEasing : IAnimationEasing
{
    public int Steps { get; }
    public bool JumpStart { get; }
    public StepsEasing(int steps, bool jumpStart = false)
    { if (steps <= 0) throw new ArgumentOutOfRangeException(nameof(steps)); Steps = steps; JumpStart = jumpStart; }
    public double Ease(double progress) => progress <= 0 ? (JumpStart ? 1d / Steps : 0) : progress >= 1 ? 1 :
        Math.Min(1, (Math.Floor(progress * Steps) + (JumpStart ? 1 : 0)) / Steps);
}

/// <summary>
/// Easing of an iteration followed by a hold (delay between iterations): the active fraction of the
/// iteration runs the inner easing, compressed; the rest is linear so a trailing hold keyframe stays put.
/// </summary>
public sealed class IterationGapEasing : IAnimationEasing
{
    private readonly IAnimationEasing _inner;
    private readonly double _active;
    public IterationGapEasing(IAnimationEasing inner, double activeFraction)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        if (!(activeFraction > 0 && activeFraction <= 1)) throw new ArgumentOutOfRangeException(nameof(activeFraction));
        _active = activeFraction;
    }
    public double Ease(double progress) => progress < _active ? _active * _inner.Ease(progress / _active) : progress;
}
