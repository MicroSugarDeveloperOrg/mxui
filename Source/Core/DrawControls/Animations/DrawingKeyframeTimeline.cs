using MicroSugar.Mxui.Animations;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Strongly typed extension point for points, sizes, thicknesses, corner radii or application values.
/// Interpolators execute on the scene thread and must respect the target property's validation.</summary>
public sealed class DrawingKeyframeTimeline<T>
{
    private readonly DrawingKeyframeSequence<T> _sequence;
    public IReadOnlyList<DrawingKeyframe<T>> Keyframes => _sequence.Frames;
    public TimeSpan TotalDuration => _sequence.TotalDuration;
    public bool IsInfinite => _sequence.IsInfinite;
    public TimeSpan Delay => _sequence.Delay;
    public T Evaluate(TimeSpan elapsed) => _sequence.Evaluate(elapsed);
    public DrawingKeyframeTimeline(IEnumerable<DrawingKeyframe<T>> keyframes, TimeSpan duration,
        Func<T, T, double, T> interpolate, Action<T, T>? validateSegment = null,
        TimeSpan delay = default, int repeatCount = 1, bool autoReverse = false,
        DrawingEasing easing = DrawingEasing.Linear, IAnimationEasing? easingFunction = null, bool iterationsPerLeg = false, bool reverseDirection = false)
    {
        if (interpolate is null) throw new ArgumentNullException(nameof(interpolate));
        _sequence = new(keyframes, duration, delay, repeatCount, autoReverse, easing,
            validateSegment ?? ((_, _) => { }), interpolate, easingFunction, iterationsPerLeg, reverseDirection);
    }
}

public static class DrawingInterpolators
{
    public static double Double(double a, double b, double t) => a + (b - a) * t;
    public static int Integer(int a, int b, double t) => (int)Math.Round(a + ((double)b - a) * t, MidpointRounding.AwayFromZero);
    public static Point Point(Point a, Point b, double t) => new(Double(a.X, b.X, t), Double(a.Y, b.Y, t));
    public static Size Size(Size a, Size b, double t) => new(Double(a.Width, b.Width, t), Double(a.Height, b.Height, t));
    public static Thickness Thickness(Thickness a, Thickness b, double t) => new(Double(a.Left, b.Left, t), Double(a.Top, b.Top, t), Double(a.Right, b.Right, t), Double(a.Bottom, b.Bottom, t));
    public static CornerRadius CornerRadius(CornerRadius a, CornerRadius b, double t) => new(Double(a.TopLeft, b.TopLeft, t), Double(a.TopRight, b.TopRight, t), Double(a.BottomRight, b.BottomRight, t), Double(a.BottomLeft, b.BottomLeft, t), Double(a.TopLeftY, b.TopLeftY, t), Double(a.TopRightY, b.TopRightY, t), Double(a.BottomRightY, b.BottomRightY, t), Double(a.BottomLeftY, b.BottomLeftY, t));
    public static T Discrete<T>(T a, T b, double t) => t < 1 ? a : b;
}
