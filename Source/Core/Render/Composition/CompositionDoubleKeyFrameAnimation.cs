using MicroSugar.Mxui.Animations;

namespace MicroSugar.Mxui.Rendering.Composition;

public enum CompositionEasing { Linear, EaseIn, EaseOut, EaseInOut }

/// <summary>Reusable builder. StartAnimation freezes a copy; editing it cannot change an active timeline.</summary>
public sealed class CompositionDoubleKeyFrameAnimation : CompositionObject
{
    private readonly SortedDictionary<double, double> _frames = new();
    private TimeSpan _duration = TimeSpan.FromMilliseconds(250), _delay;
    private int _iterations = 1;
    private bool _reverse, _hold;
    private CompositionEasing _easing;
    private IAnimationEasing? _easingFunction;
    private readonly Dictionary<double, IAnimationEasing> _segmentEasing = new();
    public IAnimationEasing? EasingFunction { get { CheckAccess(); return _easingFunction; } set { CheckAccess(); _easingFunction = value; } }
    public TimeSpan Duration { get { CheckAccess(); return _duration; } set { CheckAccess(); if (value <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(value)); _duration = value; } }
    public TimeSpan Delay { get { CheckAccess(); return _delay; } set { CheckAccess(); if (value < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(value)); _delay = value; } }
    public int IterationCount { get { CheckAccess(); return _iterations; } set { CheckAccess(); if (value < 0) throw new ArgumentOutOfRangeException(nameof(value)); _iterations = value; } }
    public bool AutoReverse { get { CheckAccess(); return _reverse; } set { CheckAccess(); _reverse = value; } }
    public bool HoldFinalValue { get { CheckAccess(); return _hold; } set { CheckAccess(); _hold = value; } }
    public CompositionEasing Easing { get { CheckAccess(); return _easing; } set { CheckAccess(); if (!Enum.IsDefined(typeof(CompositionEasing), value)) throw new ArgumentOutOfRangeException(nameof(value)); _easing = value; } }
    internal CompositionDoubleKeyFrameAnimation(MxuiCompositor compositor) : base(compositor) { }
    public void InsertKeyFrame(double progress, double value, IAnimationEasing? easing = null)
    {
        CheckAccess(); CompositionVisual.Finite(progress); CompositionVisual.Finite(value);
        if (progress < 0 || progress > 1) throw new ArgumentOutOfRangeException(nameof(progress));
        if (_frames.Count >= 256 && !_frames.ContainsKey(progress)) throw new InvalidOperationException("Keyframe budget exceeded.");
        _frames[progress] = value;
        if (easing is null) _segmentEasing.Remove(progress); else _segmentEasing[progress] = easing;
    }
    internal FrozenTimeline Freeze(CompositionProperty<double> property, double initial)
    {
        CheckAccess();
        if (Duration <= TimeSpan.Zero || Delay < TimeSpan.Zero || IterationCount < 0 || !Enum.IsDefined(typeof(CompositionEasing), Easing))
            throw new ArgumentOutOfRangeException(nameof(Duration), "Timeline duration, delay, iterations or easing is invalid.");
        var frames = new SortedDictionary<double, double>(_frames);
        if (!frames.ContainsKey(0)) frames.Add(0, initial);
        if (!frames.ContainsKey(1)) throw new InvalidOperationException("A final keyframe at 1 is required.");
        double? previous = null;
        foreach (var pair in frames)
        {
            CompositionVisual.Validate(property, pair.Value);
            if ((ReferenceEquals(property, CompositionVisual.ScaleXProperty) || ReferenceEquals(property, CompositionVisual.ScaleYProperty)) &&
                previous.HasValue && Math.Sign(previous.Value) != Math.Sign(pair.Value))
                throw new ArgumentException("Scale animations cannot pass through a singular transform.");
            previous = pair.Value;
        }
        _ = checked(Duration.Ticks * (AutoReverse ? 2L : 1L));
        var total = IterationCount == 0 ? 0 : checked(Duration.Ticks * IterationCount * (AutoReverse ? 2L : 1L));
        _ = checked(total + Delay.Ticks);
        return new(frames.ToArray(), Duration.Ticks, Delay.Ticks, total, AutoReverse, HoldFinalValue, Easing, EasingFunction, frames.Keys.Select(key => _segmentEasing.TryGetValue(key, out var curve) ? curve : null).ToArray());
    }
    internal sealed class FrozenTimeline(KeyValuePair<double, double>[] frames, long duration, long delay,
        long total, bool reverse, bool hold, CompositionEasing easing, IAnimationEasing? easingFunction, IAnimationEasing?[] segmentEasing)
    {
        public bool Hold { get; } = hold;
        internal TimeSpan TotalDuration { get; } = total == 0 ? TimeSpan.MaxValue : TimeSpan.FromTicks(total + delay);
        internal IAnimationEasing? EasingFunction { get; } = easingFunction;
        internal IReadOnlyList<IAnimationEasing?> SegmentEasing { get; } = Array.AsReadOnly(segmentEasing);
        internal IReadOnlyList<KeyValuePair<double, double>> KeyFrames { get; } = Array.AsReadOnly(frames);
        internal TimeSpan Duration { get; } = TimeSpan.FromTicks(duration);
        internal TimeSpan Delay { get; } = TimeSpan.FromTicks(delay);
        internal int Iterations { get; } = checked((int)(total / duration / (reverse ? 2 : 1)));
        internal bool AutoReverse { get; } = reverse;
        internal CompositionEasing Easing { get; } = easing;
        public bool Sample(long elapsed, out double value)
        {
            var time = Math.Max(0, elapsed - delay);
            var complete = total != 0 && elapsed >= delay && time >= total;
            var segment = complete ? (AutoReverse ? 0 : 1d) : (time % duration) / (double)duration;
            if (!complete && AutoReverse && (time / duration) % 2 != 0) segment = 1 - segment;
            var upper = 1;
            while (upper < frames.Length - 1 && segment > frames[upper].Key) upper++;
            var a = frames[upper - 1]; var b = frames[upper];
            var t = Math.Max(0, Math.Min(1, (segment - a.Key) / (b.Key - a.Key)));
            t = Easing switch
            {
                CompositionEasing.EaseIn => t * t,
                CompositionEasing.EaseOut => 1 - (1 - t) * (1 - t),
                CompositionEasing.EaseInOut => t < 0.5 ? 2 * t * t : 1 - 2 * (1 - t) * (1 - t),
                _ => t
            };
            var curve = segmentEasing[upper] ?? EasingFunction;
            if (curve is not null) t = AnimationEasingValue.Sample(curve, t);
            value = a.Value * (1 - t) + b.Value * t;
            return complete;
        }
    }
}
