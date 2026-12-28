using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.WinUI.Rendering;

// Fixed, typed Composition expressions, not a runtime markup/reflection serializer.
// All members read ONE normalized progress. The state gate keeps preparation invisible
// and switches every member to its explicit baseline on withdrawal.
internal sealed class WinUICompositionGroupPlan
{
    internal const IndependentCompositionGroupGuarantees Guarantees =
        IndependentCompositionGroupGuarantees.CommonTimeOrigin | IndependentCompositionGroupGuarantees.AtomicStart |
        IndependentCompositionGroupGuarantees.AtomicPauseResume | IndependentCompositionGroupGuarantees.AtomicCancelAndRestore |
        IndependentCompositionGroupGuarantees.LayerLocalTopLeft;
    internal TimeSpan Duration { get; }
    internal bool StartsPaused { get; }
    internal IReadOnlyList<Member> Members { get; }

    internal WinUICompositionGroupPlan(IndependentCompositionAnimationGroup group,
        Func<CompositionProperty<double>, double> previousValue)
    {
        ArgumentNullException.ThrowIfNull(group); ArgumentNullException.ThrowIfNull(previousValue);
        var ticks = group.Animations.Max(EndTicks);
        // WinUI's keyframe clock has a 1ms..24day duration range. Also reject a
        // timeline whose shortest leg disappears in its float normalized time domain.
        if (ticks < TimeSpan.TicksPerMillisecond || ticks > TimeSpan.FromDays(24).Ticks)
            throw new NotSupportedException("The WinUI group clock supports durations from 1ms to 24 days.");
        Duration = TimeSpan.FromTicks(ticks); StartsPaused = group.StartsPaused;
        var members = new Member[group.Animations.Count];
        for (var i = 0; i < members.Length; i++)
        {
            var request = group.Animations[i];
            var duration = (float)(request.Duration.Ticks / (double)ticks);
            var delay = (float)(request.Delay.Ticks / (double)ticks);
            var end = (float)(EndTicks(request) / (double)ticks);
            if (request.Duration < TimeSpan.FromMilliseconds(1) || duration < 1e-6f || delay + duration <= delay)
                throw new NotSupportedException("The WinUI group member cannot be represented by its bounded float clock.");
            var baseline = group.Baselines.Single(value => value.Property == request.Property).Value;
            var previous = previousValue(request.Property);
            IndependentDoubleAnimation.ValidateValue(request.Property, previous);
            members[i] = new(request, previous, baseline, duration, delay, end, request.KeyFrames.Count == 0 ? null : "Track" + i, ticks);
        }
        Members = Array.AsReadOnly(members);
    }

    internal const int MaximumTrackFrames = 1024;
    /// <summary>Key frames of every leg on the normalized group clock. Native frames need ascending positions, so a jump
    /// between two legs takes the smallest possible step.</summary>
    private static IReadOnlyList<KeyValuePair<float, float>> Expand(IndependentDoubleAnimation request, long ticks)
    {
        var legs = (long)request.IterationCount * (request.AutoReverse ? 2 : 1); var count = request.KeyFrames.Count;
        if (legs * count + 2 > MaximumTrackFrames) throw new NotSupportedException("The WinUI group clock cannot hold that many key frames.");
        var frames = new List<KeyValuePair<float, float>>(); var last = -1f;
        void Add(double position, double value)
        {
            var at = Math.Min(1, Math.Max(0, (float)position)); if (at <= last) at = MathF.BitIncrement(last);
            if (at > 1) { frames[^1] = new(frames[^1].Key, (float)value); return; }
            frames.Add(new(at, (float)value)); last = at;
        }
        if (request.Delay > TimeSpan.Zero) Add(0, request.KeyFrames[0].Value);
        for (var leg = 0; leg < legs; leg++)
            for (var i = 0; i < count; i++)
            {
                var reversed = request.AutoReverse && leg % 2 != 0; var frame = request.KeyFrames[reversed ? count - 1 - i : i];
                Add((request.Delay.Ticks + (leg + (reversed ? 1 - frame.Progress : frame.Progress)) * request.Duration.Ticks) / ticks, frame.Value);
            }
        if (last < 1) Add(1, frames[^1].Value);
        return frames.AsReadOnly();
    }

    private static long EndTicks(IndependentDoubleAnimation animation)
        => checked(animation.Delay.Ticks + animation.Duration.Ticks * animation.IterationCount * (animation.AutoReverse ? 2L : 1L));

    internal sealed class Member
    {
        internal IndependentDoubleAnimation Request { get; }
        internal CompositionProperty<double> Property { get; }
        internal string Target { get; }
        /// <summary>3D projection members animate a scalar of the layer's projection property set, not the visual.</summary>
        internal bool OnProjection { get; }
        internal double Previous { get; }
        internal double Baseline { get; }
        internal IReadOnlyList<KeyValuePair<string, float>> Parameters { get; }
        internal string Expression { get; }
        /// <summary>A scalar of the clock with its own key frames. It starts, pauses and ends together with Progress.</summary>
        internal string? TrackName { get; }
        internal IReadOnlyList<KeyValuePair<float, float>> Track { get; } = Array.Empty<KeyValuePair<float, float>>();

        internal Member(IndependentDoubleAnimation request, double previous, double baseline, float duration, float delay, float end, string? track = null, long ticks = 0)
        {
            Request = request; Property = request.Property; Previous = previous; Baseline = baseline;
            Target = Property.Name switch
            {
                "Opacity" => "Opacity", "OffsetX" => "Offset.X", "OffsetY" => "Offset.Y",
                "ScaleX" => "Scale.X", "ScaleY" => "Scale.Y", "RotationAngle" => "RotationAngle",
                "RotationAngleX" => "AngleX", "RotationAngleY" => "AngleY", "PerspectiveDepth" => "Depth", "CenterPoint.X" => "CX", "CenterPoint.Y" => "CY",
                _ => throw new NotSupportedException("Unsupported independent presentation property.")
            };
            OnProjection = IndependentCompositionProjection.IsProjectionProperty(Property);
            var phase = $"Mod(Max(0, clock.Progress - delay) / duration, {(request.AutoReverse ? "2" : "1")})";
            var progress = request.AutoReverse ? $"({phase} <= 1 ? {phase} : 2 - {phase})" : phase;
            // Same quadratic definitions as the shared clock; the existing scalar native
            // path is still Bezier, so the feature's ExactEasings declaration stays conservative.
            var eased = request.Easing switch
            {
                CompositionEasing.EaseIn => $"Square({progress})",
                CompositionEasing.EaseOut => $"(1 - Square(1 - {progress}))",
                CompositionEasing.EaseInOut => $"({progress} < 0.5 ? 2 * Square({progress}) : 1 - 2 * Square(1 - {progress}))",
                _ => progress
            };
            if (track is not null) { TrackName = track; Track = Expand(request, ticks); }
            var value = track is null ? $"fromValue + (toValue - fromValue) * {eased}" : "clock." + track;
            Expression = "clock.State < 0.5 ? previous : (clock.State > 1.5 ? baseline : " +
                "(clock.Progress < delay ? fromValue : (clock.Progress >= end ? finalValue : " +
                value + ")))";
            Parameters = Array.AsReadOnly(new KeyValuePair<string, float>[]
            {
                new("previous", (float)previous), new("baseline", (float)baseline),
                new("fromValue", (float)request.From), new("toValue", (float)request.To),
                new("duration", duration), new("delay", delay), new("end", end),
                new("finalValue", (float)(request.HoldFinalValue ? request.AutoReverse ? request.From : request.To : baseline))
            });
        }
    }
}
