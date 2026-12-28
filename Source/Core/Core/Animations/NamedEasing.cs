namespace MicroSugar.Mxui.Animations;

/// <summary>Named easing curves with the standard XAML easing names and formulas
/// (Back, Bounce, Circular, Cubic, Elastic, Exponential, Quadratic,
/// Quartic, Quintic and Sine, each In/Out/InOut). XAML easing names compile to these.</summary>
public enum NamedEasingKind
{
    BackEaseIn, BackEaseOut, BackEaseInOut,
    BounceEaseIn, BounceEaseOut, BounceEaseInOut,
    CircularEaseIn, CircularEaseOut, CircularEaseInOut,
    CubicEaseIn, CubicEaseOut, CubicEaseInOut,
    ElasticEaseIn, ElasticEaseOut, ElasticEaseInOut,
    ExponentialEaseIn, ExponentialEaseOut, ExponentialEaseInOut,
    QuadraticEaseIn, QuadraticEaseOut, QuadraticEaseInOut,
    QuarticEaseIn, QuarticEaseOut, QuarticEaseInOut,
    QuinticEaseIn, QuinticEaseOut, QuinticEaseInOut,
    SineEaseIn, SineEaseOut, SineEaseInOut,
}

/// <summary>Immutable named easing. Back and Elastic overshoot, as in the standard formulas.</summary>
public sealed class NamedEasing : IAnimationEasing
{
    private const double HalfPi = Math.PI / 2;

    public NamedEasingKind Kind { get; }

    public NamedEasing(NamedEasingKind kind)
    {
        if (!Enum.IsDefined(typeof(NamedEasingKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        Kind = kind;
    }

    public double Ease(double p) => Kind switch
    {
        NamedEasingKind.BackEaseIn => BackIn(p),
        NamedEasingKind.BackEaseOut => 1 - BackIn(1 - p),
        NamedEasingKind.BackEaseInOut => p < 0.5 ? 0.5 * BackIn(2 * p) : 0.5 * (1 - BackIn(1 - (2 * p - 1))) + 0.5,
        NamedEasingKind.BounceEaseIn => 1 - BounceOut(1 - p),
        NamedEasingKind.BounceEaseOut => BounceOut(p),
        NamedEasingKind.BounceEaseInOut => p < 0.5 ? 0.5 * (1 - BounceOut(1 - 2 * p)) : 0.5 * BounceOut(2 * p - 1) + 0.5,
        NamedEasingKind.CircularEaseIn => 1 - Math.Sqrt(1 - p * p),
        NamedEasingKind.CircularEaseOut => Math.Sqrt((2 - p) * p),
        NamedEasingKind.CircularEaseInOut => p < 0.5
            ? 0.5 * (1 - Math.Sqrt(1 - 4 * p * p))
            : 0.5 * (Math.Sqrt(-(2 * p - 3) * (2 * p - 1)) + 1),
        NamedEasingKind.CubicEaseIn => p * p * p,
        NamedEasingKind.CubicEaseOut => Pow(p - 1, 3) + 1,
        NamedEasingKind.CubicEaseInOut => p < 0.5 ? 4 * p * p * p : 0.5 * Pow(2 * p - 2, 3) + 1,
        NamedEasingKind.ElasticEaseIn => Math.Sin(13 * HalfPi * p) * Math.Pow(2, 10 * (p - 1)),
        NamedEasingKind.ElasticEaseOut => Math.Sin(-13 * HalfPi * (p + 1)) * Math.Pow(2, -10 * p) + 1,
        NamedEasingKind.ElasticEaseInOut => p < 0.5
            ? 0.5 * Math.Sin(13 * HalfPi * (2 * p)) * Math.Pow(2, 10 * (2 * p - 1))
            : 0.5 * (Math.Sin(-13 * HalfPi * (2 * p - 1 + 1)) * Math.Pow(2, -10 * (2 * p - 1)) + 2),
        NamedEasingKind.ExponentialEaseIn => p <= 0 ? 0 : Math.Pow(2, 10 * (p - 1)),
        NamedEasingKind.ExponentialEaseOut => p >= 1 ? 1 : 1 - Math.Pow(2, -10 * p),
        NamedEasingKind.ExponentialEaseInOut => p <= 0 ? 0 : p >= 1 ? 1 :
            p < 0.5 ? 0.5 * Math.Pow(2, 20 * p - 10) : -0.5 * Math.Pow(2, -20 * p + 10) + 1,
        NamedEasingKind.QuadraticEaseIn => p * p,
        NamedEasingKind.QuadraticEaseOut => -(p * (p - 2)),
        NamedEasingKind.QuadraticEaseInOut => p < 0.5 ? 2 * p * p : -2 * p * p + 4 * p - 1,
        NamedEasingKind.QuarticEaseIn => Pow(p, 4),
        NamedEasingKind.QuarticEaseOut => Pow(p - 1, 3) * (1 - p) + 1,
        NamedEasingKind.QuarticEaseInOut => p < 0.5 ? 8 * Pow(p, 4) : -8 * Pow(p - 1, 4) + 1,
        NamedEasingKind.QuinticEaseIn => Pow(p, 5),
        NamedEasingKind.QuinticEaseOut => Pow(p - 1, 5) + 1,
        NamedEasingKind.QuinticEaseInOut => p < 0.5 ? 16 * Pow(p, 5) : 0.5 * Pow(2 * p - 2, 5) + 1,
        NamedEasingKind.SineEaseIn => Math.Sin((p - 1) * HalfPi) + 1,
        NamedEasingKind.SineEaseOut => Math.Sin(p * HalfPi),
        NamedEasingKind.SineEaseInOut => 0.5 * (1 - Math.Cos(p * Math.PI)),
        _ => p
    };

    private static double Pow(double value, int exponent)
    {
        var result = 1d;
        for (var i = 0; i < exponent; i++) result *= value;
        return result;
    }

    private static double BackIn(double p) => p * p * p - p * Math.Sin(p * Math.PI);

    private static double BounceOut(double p) =>
        p < 4 / 11d ? 121 * p * p / 16 :
        p < 8 / 11d ? 363 / 40d * p * p - 99 / 10d * p + 17 / 5d :
        p < 9 / 10d ? 4356 / 361d * p * p - 35442 / 1805d * p + 16061 / 1805d :
        54 / 5d * p * p - 513 / 25d * p + 268 / 25d;
}
