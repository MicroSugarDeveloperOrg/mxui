using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Android.Rendering;

// Android's native timing is integral milliseconds. Reject, rather than silently
// quantize, groups that cannot preserve the requested member/end relationships.
internal sealed class AndroidCompositionGroupPlan
{
    internal const IndependentCompositionGroupGuarantees Guarantees = (IndependentCompositionGroupGuarantees)31;
    internal bool StartsPaused { get; }
    internal long Duration { get; }
    internal IReadOnlyList<Member> Members { get; }
    internal AndroidCompositionGroupPlan(IndependentCompositionAnimationGroup group, Func<CompositionProperty<double>, double> previous)
    {
        ArgumentNullException.ThrowIfNull(group); ArgumentNullException.ThrowIfNull(previous);
        StartsPaused = group.StartsPaused;
        var members = new Member[group.Animations.Count];
        for (var i = 0; i < members.Length; i++)
        {
            var request = group.Animations[i];
            if (request.Duration.Ticks % TimeSpan.TicksPerMillisecond != 0 || request.Delay.Ticks % TimeSpan.TicksPerMillisecond != 0)
                throw new NotSupportedException("Android Animator groups require exact integral millisecond timing.");
            var old = previous(request.Property); IndependentDoubleAnimation.ValidateValue(request.Property, old);
            members[i] = new(request, old, group.Baselines.Single(b => b.Property == request.Property).Value);
        }
        Members = Array.AsReadOnly(members); Duration = members.Max(member => member.End);
    }
    internal sealed class Member
    {
        internal IndependentDoubleAnimation Request { get; }
        internal CompositionProperty<double> Property => Request.Property;
        internal double Previous { get; }
        internal double Baseline { get; }
        internal long Duration => Request.Duration.Ticks / TimeSpan.TicksPerMillisecond;
        internal long Delay => Request.Delay.Ticks / TimeSpan.TicksPerMillisecond;
        internal int RepeatCount => checked(Request.IterationCount * (Request.AutoReverse ? 2 : 1) - 1);
        internal long End => checked(Delay + Duration * ((long)RepeatCount + 1));
        internal string Name { get; }
        internal Member(IndependentDoubleAnimation request, double previous, double baseline)
        {
            Request = request; Previous = previous; Baseline = baseline;
            Name = request.Property.Name switch
            { "Opacity" => "alpha", "OffsetX" => "translationX", "OffsetY" => "translationY", "ScaleX" => "scaleX", "ScaleY" => "scaleY", "RotationAngle" => "rotation", _ => throw new NotSupportedException("Unsupported native property.") };
        }
    }
}
