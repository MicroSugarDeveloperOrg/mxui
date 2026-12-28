using MicroSugar.Mxui.Animations;

namespace MicroSugar.Mxui.DrawControls;

public enum DrawingEasing { Linear, EaseIn, EaseOut, EaseInOut }

/// <summary>Immutable double timeline evaluated from frame deltas, independent of wall-clock time.</summary>
public sealed class DrawingDoubleTimeline
{
    public double From { get; }
    public double To { get; }
    public TimeSpan Duration { get; }
    public TimeSpan Delay { get; }
    public int RepeatCount { get; }
    public bool AutoReverse { get; }
    public DrawingEasing Easing { get; }
    public IAnimationEasing? EasingFunction { get; }
    public bool IsInfinite => RepeatCount == 0;
    public bool IterationsPerLeg { get; }
    public bool ReverseDirection { get; }

    public DrawingDoubleTimeline(double from, double to, TimeSpan duration,
        TimeSpan delay = default, int repeatCount = 1, bool autoReverse = false,
        DrawingEasing easing = DrawingEasing.Linear, IAnimationEasing? easingFunction = null, bool iterationsPerLeg = false, bool reverseDirection = false)
    {
        if (double.IsNaN(from) || double.IsInfinity(from) ||
            double.IsNaN(to) || double.IsInfinity(to) ||
            double.IsInfinity(to - from)) throw new ArgumentOutOfRangeException(nameof(from));
        if (duration <= TimeSpan.Zero || delay < TimeSpan.Zero || repeatCount < 0 ||
            !Enum.IsDefined(typeof(DrawingEasing), easing)) throw new ArgumentOutOfRangeException(nameof(duration));
        _ = checked(duration.Ticks * (autoReverse && !iterationsPerLeg ? 2L : 1L));
        if (repeatCount != 0) _ = checked(duration.Ticks * (autoReverse && !iterationsPerLeg ? 2L : 1L) * repeatCount + delay.Ticks);
        From = from; To = to; Duration = duration; Delay = delay;
        RepeatCount = repeatCount; AutoReverse = autoReverse; Easing = easing; EasingFunction = easingFunction; IterationsPerLeg = iterationsPerLeg; ReverseDirection = reverseDirection;
    }

    public TimeSpan TotalDuration => IsInfinite ? TimeSpan.MaxValue : TimeSpan.FromTicks(
        checked(Duration.Ticks * (AutoReverse && !IterationsPerLeg ? 2L : 1L) * RepeatCount + Delay.Ticks));

    public double Evaluate(TimeSpan elapsed)
    {
        if (elapsed <= Delay) return ReverseDirection ? To : From;
        if (!IsInfinite && elapsed >= TotalDuration) return (AutoReverse && (!IterationsPerLeg || RepeatCount % 2 == 0)) ^ ReverseDirection ? From : To;
        var tick = elapsed.Ticks - Delay.Ticks;
        var leg = tick / Duration.Ticks;
        var progress = (double)(tick % Duration.Ticks) / Duration.Ticks;
        if ((AutoReverse && leg % 2 != 0) ^ ReverseDirection) progress = 1 - progress;
        progress = Easing switch
        {
            DrawingEasing.EaseIn => progress * progress,
            DrawingEasing.EaseOut => 1 - (1 - progress) * (1 - progress),
            DrawingEasing.EaseInOut => progress < 0.5
                ? 2 * progress * progress
                : 1 - 2 * (1 - progress) * (1 - progress),
            _ => progress
        };
        if (EasingFunction is not null) progress = AnimationEasingValue.Sample(EasingFunction, progress);
        return From + (To - From) * progress;
    }
}
