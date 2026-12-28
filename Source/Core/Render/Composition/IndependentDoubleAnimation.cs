namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>A value at a progress from 0 to 1. The movement between two key frames is straight.</summary>
public readonly record struct IndependentKeyFrame(double Progress, double Value);

/// <summary>Immutable, typed request for a native decorative layer. Explicit endpoints make
/// redirection deterministic without pretending to synchronously read native presentation state.</summary>
public sealed class IndependentDoubleAnimation
{
    public CompositionProperty<double> Property { get; }
    internal TimeSpan InitialPosition { get; private set; }
    internal IndependentDoubleAnimation FromPosition(TimeSpan position)
    {
        if (position == TimeSpan.Zero) return this;
        var copy = (IndependentDoubleAnimation)MemberwiseClone();
        copy.InitialPosition = position;
        return copy;
    }
    public double From { get; }
    public double To { get; }
    public TimeSpan Duration { get; }
    public TimeSpan Delay { get; }
    public CompositionEasing Easing { get; }
    public int IterationCount { get; }
    public bool AutoReverse { get; }
    public bool HoldFinalValue { get; }
    /// <summary>Empty for an animation between two values.</summary>
    public IReadOnlyList<IndependentKeyFrame> KeyFrames { get; } = Array.Empty<IndependentKeyFrame>();
    internal const int MaximumKeyFrames = 256;
    internal double Sample(TimeSpan position, double baseline)
    {
        if (position < Delay) return From;
        var elapsed = position.Ticks - Delay.Ticks;
        if (elapsed >= Duration.Ticks * IterationCount * (AutoReverse ? 2L : 1L)) return HoldFinalValue ? AutoReverse ? From : To : baseline;
        var segment = elapsed / Duration.Ticks;
        var t = (elapsed % Duration.Ticks) / (double)Duration.Ticks;
        if (AutoReverse && segment % 2 != 0) t = 1 - t;
        return ValueAt(t);
    }

    /// <summary>The value at a progress from 0 to 1 within one iteration, before AutoReverse.</summary>
    internal double ValueAt(double t)
    {
        if (KeyFrames.Count == 0)
        {
            t = Easing switch { CompositionEasing.EaseIn => t * t, CompositionEasing.EaseOut => 1 - (1 - t) * (1 - t),
                CompositionEasing.EaseInOut => t < .5 ? 2 * t * t : 1 - 2 * (1 - t) * (1 - t), _ => t };
            return From + (To - From) * t;
        }
        int low = 0, high = KeyFrames.Count - 1;
        while (low + 1 < high)
        {
            var middle = (low + high) / 2;
            if (KeyFrames[middle].Progress <= t) low = middle; else high = middle;
        }
        var (a, b) = (KeyFrames[low], KeyFrames[high]);
        return a.Value + (b.Value - a.Value) * Math.Max(0, Math.Min(1, (t - a.Progress) / (b.Progress - a.Progress)));
    }

    /// <summary>Straight pieces from 0 to 1. A custom easing, a spring or inertia becomes these points, so that every
    /// platform clock plays the same movement. The easing is linear.</summary>
    public IndependentDoubleAnimation(CompositionProperty<double> property, IReadOnlyList<IndependentKeyFrame> keyFrames,
        TimeSpan duration, TimeSpan delay = default, int iterationCount = 1, bool autoReverse = false, bool holdFinalValue = false)
        : this(property, First(keyFrames), keyFrames[keyFrames.Count - 1].Value, duration, CompositionEasing.Linear, delay, iterationCount, autoReverse, holdFinalValue)
    {
        var frames = keyFrames.ToArray();
        if (frames[0].Progress != 0 || frames[frames.Length - 1].Progress != 1) throw new ArgumentException("Key frames go from 0 to 1.", nameof(keyFrames));
        for (var index = 1; index < frames.Length; index++)
        {
            if (!(frames[index].Progress > frames[index - 1].Progress)) throw new ArgumentException("Key frame progress must increase.", nameof(keyFrames));
            ValidateValue(property, frames[index].Value);
            if ((ReferenceEquals(property, CompositionVisual.ScaleXProperty) || ReferenceEquals(property, CompositionVisual.ScaleYProperty)) &&
                Math.Sign(frames[index].Value) != Math.Sign(frames[0].Value))
                throw new ArgumentException("Scale animations cannot pass through zero.", nameof(keyFrames));
        }
        KeyFrames = Array.AsReadOnly(frames);
    }

    private static double First(IReadOnlyList<IndependentKeyFrame> keyFrames)
    {
        if (keyFrames is null) throw new ArgumentNullException(nameof(keyFrames));
        if (keyFrames.Count is < 2 or > MaximumKeyFrames) throw new ArgumentException($"An animation takes 2 to {MaximumKeyFrames} key frames.", nameof(keyFrames));
        return keyFrames[0].Value;
    }

    /// <summary>Sample a curve over the duration. Points stay out where a straight line is close enough.</summary>
    internal static IReadOnlyList<IndependentKeyFrame> SampleCurve(Func<double, double> value, double tolerance)
    {
        const int steps = MaximumKeyFrames - 1;
        var samples = new double[steps + 1];
        for (var index = 0; index <= steps; index++) samples[index] = value(index / (double)steps);
        var frames = new List<IndependentKeyFrame> { new(0, samples[0]) };
        for (var start = 0; start < steps;)
        {
            var end = start + 1;
            while (end < steps && Straight(start, end + 1)) end++;
            frames.Add(new(end / (double)steps, samples[end])); start = end;
        }
        return frames;
        bool Straight(int from, int to)
        {
            for (var index = from + 1; index < to; index++)
                if (Math.Abs(samples[from] + (samples[to] - samples[from]) * (index - from) / (to - from) - samples[index]) > tolerance) return false;
            return true;
        }
    }
    public IndependentDoubleAnimation(CompositionProperty<double> property, double from, double to,
        TimeSpan duration, CompositionEasing easing = CompositionEasing.Linear, TimeSpan delay = default,
        int iterationCount = 1, bool autoReverse = false, bool holdFinalValue = false)
    {
        Property = property ?? throw new ArgumentNullException(nameof(property));
        ValidateValue(property, from); ValidateValue(property, to);
        if ((ReferenceEquals(property, CompositionVisual.ScaleXProperty) || ReferenceEquals(property, CompositionVisual.ScaleYProperty)) && Math.Sign(from) != Math.Sign(to))
            throw new ArgumentException("Scale animations cannot pass through zero.");
        if ((ReferenceEquals(property, CompositionVisual.PerspectiveDepthProperty) || ReferenceEquals(property, CompositionVisual.CenterPointXProperty) ||
            ReferenceEquals(property, CompositionVisual.CenterPointYProperty)) && from != to)
            throw new ArgumentException("Perspective depth and the projection center are fixed layer parameters.");
        if (duration <= TimeSpan.Zero || delay < TimeSpan.Zero || iterationCount <= 0 || autoReverse && iterationCount > int.MaxValue / 2 || !Enum.IsDefined(typeof(CompositionEasing), easing))
            throw new ArgumentOutOfRangeException(nameof(duration));
        _ = checked(duration.Ticks * iterationCount * (autoReverse ? 2L : 1L) + delay.Ticks);
        From = from; To = to; Duration = duration; Delay = delay; Easing = easing;
        IterationCount = iterationCount; AutoReverse = autoReverse; HoldFinalValue = holdFinalValue;
    }
    /// <summary>Validate an independently published baseline with the same numeric rules as the shared tree.</summary>
    public static void ValidateValue(CompositionProperty<double> property, double value)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (property != CompositionVisual.OpacityProperty && property != CompositionVisual.OffsetXProperty &&
            property != CompositionVisual.OffsetYProperty && property != CompositionVisual.ScaleXProperty &&
            property != CompositionVisual.ScaleYProperty && property != CompositionVisual.RotationAngleProperty &&
            !IndependentCompositionProjection.IsProjectionProperty(property))
            throw new NotSupportedException("Independent layers support opacity, translation, scale, rotation and 3D projection only.");
        CompositionVisual.Validate(property, value);
    }

    public static RenderSurfaceInfo ValidateBounds(Rect bounds, RenderSurfaceInfo surface)
    {
        if(surface is null)throw new ArgumentNullException(nameof(surface));
        if (double.IsNaN(bounds.X) || double.IsInfinity(bounds.X) || double.IsNaN(bounds.Y) || double.IsInfinity(bounds.Y) ||
            Math.Abs(bounds.X) > 1e8 || Math.Abs(bounds.Y) > 1e8 || double.IsNaN(bounds.Width) || double.IsNaN(bounds.Height) ||
            bounds.Width <= 0 || bounds.Height <= 0 || bounds.Width > 16384 || bounds.Height > 16384)
            throw new ArgumentOutOfRangeException(nameof(bounds));
        return new RenderSurfaceInfo(new Size(bounds.Width, bounds.Height),
            checked((int)Math.Ceiling(bounds.Width * surface.ScaleX)), checked((int)Math.Ceiling(bounds.Height * surface.ScaleY)),
            surface.ScaleX, surface.ScaleY, surface.Generation);
    }
}
