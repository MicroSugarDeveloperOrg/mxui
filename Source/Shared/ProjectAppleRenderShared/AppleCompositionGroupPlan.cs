using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering.Apple;

// Pure typed request/timing preparation shared by iOS/macOS, tests and AOT smoke.
// Never reflects over models and never expands repeat counts into frame arrays.
internal sealed class AppleCompositionGroupPlan
{
    internal const IndependentCompositionGroupGuarantees Guarantees =
        IndependentCompositionGroupGuarantees.CommonTimeOrigin | IndependentCompositionGroupGuarantees.AtomicStart |
        IndependentCompositionGroupGuarantees.AtomicPauseResume | IndependentCompositionGroupGuarantees.AtomicCancelAndRestore |
        IndependentCompositionGroupGuarantees.LayerLocalTopLeft;
    // CA treats a zero animation BeginTime specially. Use a private, fixed positive
    // layer origin instead of a large absolute media time for child phase arithmetic.
    internal const double Origin = 1;
    internal double Duration { get; }
    internal double InitialPosition { get; }
    internal bool StartsPaused { get; }
    internal IReadOnlyList<Member> Members { get; }

    internal AppleCompositionGroupPlan(IndependentCompositionAnimationGroup group,
        Func<CompositionProperty<double>, double> previousValue)
    {
        ArgumentNullException.ThrowIfNull(group); ArgumentNullException.ThrowIfNull(previousValue);
        Duration = TimeSpan.FromTicks(group.Animations.Max(EndTicks)).TotalSeconds;
        StartsPaused = group.StartsPaused;
        InitialPosition = group.Animations[0].InitialPosition.TotalSeconds;
        var members = new Member[group.Animations.Count];
        for (var i = 0; i < members.Length; i++)
        {
            var request = group.Animations[i];
            // Core repeat count is an int; CA's is a float. Reject silent rounding.
            if ((double)(float)request.IterationCount != request.IterationCount ||
                Origin + request.Delay.TotalSeconds + request.Duration.TotalSeconds <= Origin + request.Delay.TotalSeconds)
                throw new NotSupportedException("This Core Animation member cannot represent its repeat count or time resolution.");
            var previous = previousValue(request.Property);
            IndependentDoubleAnimation.ValidateValue(request.Property, previous);
            members[i] = new(request, previous, group.Baselines.Single(value => value.Property == request.Property).Value);
        }
        Members = Array.AsReadOnly(members);
    }

    internal void ValidateParentTime(double time)
    {
        AppleCompositionLayerTiming.Validate(time);
        foreach (var member in Members)
            if (time + member.Request.Duration.TotalSeconds <= time)
                throw new NotSupportedException("The parent clock cannot represent this group's shortest leg.");
    }
    private static long EndTicks(IndependentDoubleAnimation request)
        => checked(request.Delay.Ticks + request.Duration.Ticks * request.IterationCount * (request.AutoReverse ? 2L : 1L));

    internal sealed class Member
    {
        internal IndependentDoubleAnimation Request { get; }
        internal CompositionProperty<double> Property => Request.Property;
        internal string KeyPath { get; }
        /// <summary>Degrees to Core Animation radians for the projection angles; 1 otherwise.</summary>
        internal double Factor { get; }
        /// <summary>Perspective depth and the projection center are written to the layer, not animated.</summary>
        internal bool IsFixed { get; }
        internal double Previous { get; }
        internal double Baseline { get; }
        internal Member(IndependentDoubleAnimation request, double previous, double baseline)
        {
            Request = request; Previous = previous; Baseline = baseline;
            KeyPath = request.Property.Name switch
            {
                "Opacity" => "opacity", "OffsetX" => "transform.translation.x", "OffsetY" => "transform.translation.y",
                "ScaleX" => "transform.scale.x", "ScaleY" => "transform.scale.y", "RotationAngle" => "transform.rotation.z",
                "RotationAngleX" => "transform.rotation.x", "RotationAngleY" => "transform.rotation.y",
                "PerspectiveDepth" or "CenterPoint.X" or "CenterPoint.Y" => string.Empty,
                _ => throw new NotSupportedException("Unsupported independent presentation property.")
            };
            IsFixed = KeyPath.Length == 0;
            Factor = request.Property.Name is "RotationAngleX" or "RotationAngleY" ? Math.PI / 180 : 1;
        }
    }
}

internal readonly record struct AppleCompositionLayerTiming(double BeginTime, double TimeOffset, float Speed)
{
    internal static AppleCompositionLayerTiming Start(double parentTime, bool paused, double position = 0)
    {
        Validate(parentTime);
        var origin = AppleCompositionGroupPlan.Origin + position;
        return new(parentTime - origin, paused ? origin : 0, paused ? 0 : 1);
    }
    internal double LocalTime(double parentTime)
    {
        Validate(parentTime);
        var local = (parentTime - BeginTime) * Speed + TimeOffset;
        Validate(local); return local;
    }
    internal AppleCompositionLayerTiming Pause(double parentTime)
        => new(BeginTime, Math.Max(AppleCompositionGroupPlan.Origin, LocalTime(parentTime)), 0);
    internal AppleCompositionLayerTiming Resume(double parentTime)
    { Validate(parentTime); return new(parentTime - TimeOffset, 0, 1); }
    internal static void Validate(double value)
    { if (!double.IsFinite(value)) throw new NotSupportedException("A finite Core Animation layer clock is required."); }
}
