using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A value at a normalized position in an immutable drawing timeline.</summary>
public readonly struct DrawingKeyframe<T>
{
    public double Position { get; }
    public T Value { get; }
    /// <summary>Easing for the segment ending at this keyframe.</summary>
    public IAnimationEasing? Easing { get; }

    public DrawingKeyframe(double position, T value, IAnimationEasing? easing = null)
    {
        if (double.IsNaN(position) || position < 0 || position > 1)
            throw new ArgumentOutOfRangeException(nameof(position));
        Position = position;
        Value = value; Easing = easing;
    }
}

internal sealed class DrawingKeyframeSequence<T>
{
    private readonly DrawingKeyframe<T>[] _frames;
    private readonly DrawingDoubleTimeline _progress;
    private readonly Func<T, T, double, T> _interpolate;
    internal IReadOnlyList<DrawingKeyframe<T>> Frames { get; }
    internal TimeSpan TotalDuration => _progress.TotalDuration;
    internal bool IsInfinite => _progress.IsInfinite;
    internal TimeSpan Delay => _progress.Delay;
    internal DrawingDoubleTimeline Timing => _progress;

    internal DrawingKeyframeSequence(IEnumerable<DrawingKeyframe<T>> frames, TimeSpan duration,
        TimeSpan delay, int repeatCount, bool autoReverse, DrawingEasing easing,
        Action<T, T> validateSegment, Func<T, T, double, T> interpolate, IAnimationEasing? easingFunction, bool iterationsPerLeg, bool reverseDirection)
    {
        if (frames is null) throw new ArgumentNullException(nameof(frames));
        _frames = frames.Take(257).ToArray();
        if (_frames.Length > 256) throw new ArgumentException("Keyframe budget exceeded.", nameof(frames));
        if (_frames.Length < 2 || _frames[0].Position != 0 || _frames[^1].Position != 1)
            throw new ArgumentException("Keyframes must begin at 0 and end at 1.", nameof(frames));
        for (var index = 1; index < _frames.Length; index++)
        {
            if (_frames[index].Position <= _frames[index - 1].Position)
                throw new ArgumentException("Keyframe positions must strictly increase.", nameof(frames));
            validateSegment(_frames[index - 1].Value, _frames[index].Value);
        }
        _progress = new DrawingDoubleTimeline(0, 1, duration, delay, repeatCount, autoReverse, easing, easingFunction, iterationsPerLeg, reverseDirection);
        _interpolate = interpolate;
        Frames = Array.AsReadOnly(_frames);
    }

    internal T Evaluate(TimeSpan elapsed)
    {
        var position = _progress.Evaluate(elapsed);
        if (position <= 0) return _frames[0].Value;
        if (position >= 1) return _frames[^1].Value;
        var low = 1; var high = _frames.Length - 1;
        while (low < high) { var mid = low + (high - low) / 2; if (_frames[mid].Position < position) low = mid + 1; else high = mid; }
        var index = low;
        var previous = _frames[index - 1];
        var next = _frames[index];
        var progress = (position - previous.Position) / (next.Position - previous.Position);
        if (next.Easing is not null) progress = AnimationEasingValue.Sample(next.Easing, progress);
        return _interpolate(previous.Value, next.Value, progress);
    }
}

/// <summary>Absolute double keyframes on the scene clock.</summary>
public sealed class DrawingDoubleKeyframeTimeline
{
    private readonly DrawingKeyframeSequence<double> _sequence;
    public IReadOnlyList<DrawingKeyframe<double>> Keyframes => _sequence.Frames;
    public TimeSpan TotalDuration => _sequence.TotalDuration;
    public bool IsInfinite => _sequence.IsInfinite;
    public TimeSpan Delay => _sequence.Delay;
    internal DrawingDoubleTimeline Timing => _sequence.Timing;
    public double Evaluate(TimeSpan elapsed) => _sequence.Evaluate(elapsed);

    public DrawingDoubleKeyframeTimeline(IEnumerable<DrawingKeyframe<double>> keyframes,
        TimeSpan duration, TimeSpan delay = default, int repeatCount = 1,
        bool autoReverse = false, DrawingEasing easing = DrawingEasing.Linear, IAnimationEasing? easingFunction = null, bool iterationsPerLeg = false, bool reverseDirection = false)
    {
        _sequence = new DrawingKeyframeSequence<double>(keyframes, duration, delay,
            repeatCount, autoReverse, easing,
            (from, to) =>
            {
                if (double.IsNaN(from) || double.IsInfinity(from) ||
                    double.IsNaN(to) || double.IsInfinity(to) || double.IsInfinity(to - from))
                    throw new ArgumentOutOfRangeException(nameof(keyframes));
            },
            (from, to, progress) => from + (to - from) * progress, easingFunction, iterationsPerLeg, reverseDirection);
    }
}

/// <summary>Affine keyframes whose every adjacent path remains invertible.</summary>
public sealed class DrawingTransformKeyframeTimeline
{
    private readonly DrawingKeyframeSequence<DrawingTransform> _sequence;
    public IReadOnlyList<DrawingKeyframe<DrawingTransform>> Keyframes => _sequence.Frames;
    public TimeSpan TotalDuration => _sequence.TotalDuration;
    public bool IsInfinite => _sequence.IsInfinite;
    public TimeSpan Delay => _sequence.Delay;
    internal DrawingDoubleTimeline Timing => _sequence.Timing;
    public DrawingTransform Evaluate(TimeSpan elapsed) => _sequence.Evaluate(elapsed);

    public DrawingTransformKeyframeTimeline(IEnumerable<DrawingKeyframe<DrawingTransform>> keyframes,
        TimeSpan duration, TimeSpan delay = default, int repeatCount = 1,
        bool autoReverse = false, DrawingEasing easing = DrawingEasing.Linear, IAnimationEasing? easingFunction = null, bool iterationsPerLeg = false, bool reverseDirection = false)
    {
        _sequence = new DrawingKeyframeSequence<DrawingTransform>(keyframes, duration, delay,
            repeatCount, autoReverse, easing,
            (from, to) => _ = new DrawingTransformTimeline(from, to, TimeSpan.FromTicks(1)),
            (from, to, progress) =>
            {
                double Lerp(double a, double b) => a + (b - a) * progress;
                return new DrawingTransform(Lerp(from.M11, to.M11), Lerp(from.M12, to.M12),
                    Lerp(from.M21, to.M21), Lerp(from.M22, to.M22),
                    Lerp(from.OffsetX, to.OffsetX), Lerp(from.OffsetY, to.OffsetY));
            }, easingFunction, iterationsPerLeg, reverseDirection);
    }
}

/// <summary>Straight-alpha sRGB color keyframes.</summary>
public sealed class DrawingColorKeyframeTimeline
{
    private readonly DrawingKeyframeSequence<Color> _sequence;
    public IReadOnlyList<DrawingKeyframe<Color>> Keyframes => _sequence.Frames;
    public TimeSpan TotalDuration => _sequence.TotalDuration;
    public bool IsInfinite => _sequence.IsInfinite;
    public TimeSpan Delay => _sequence.Delay;
    public Color Evaluate(TimeSpan elapsed) => _sequence.Evaluate(elapsed);

    public DrawingColorKeyframeTimeline(IEnumerable<DrawingKeyframe<Color>> keyframes,
        TimeSpan duration, TimeSpan delay = default, int repeatCount = 1,
        bool autoReverse = false, DrawingEasing easing = DrawingEasing.Linear, IAnimationEasing? easingFunction = null, bool iterationsPerLeg = false, bool reverseDirection = false)
    {
        _sequence = new DrawingKeyframeSequence<Color>(keyframes, duration, delay,
            repeatCount, autoReverse, easing, (_, _) => { },
            (from, to, progress) =>
            {
                byte Lerp(byte a, byte b) => (byte)Math.Round(a + (b - a) * progress,
                    MidpointRounding.AwayFromZero);
                return Color.FromArgb(Lerp(from.A, to.A), Lerp(from.R, to.R),
                    Lerp(from.G, to.G), Lerp(from.B, to.B));
            }, easingFunction, iterationsPerLeg, reverseDirection);
    }
}
