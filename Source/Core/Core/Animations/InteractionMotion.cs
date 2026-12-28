namespace MicroSugar.Mxui.Animations;

public enum InteractionMotionPhase { Idle, Drag, Inertia, Spring }

/// <summary>One scalar owner for drag, analytic inertia and spring/snap handoff. The public
/// position stays in the prepared range; it never advances into unprepared virtual content.
/// Platform-neutral and frame-subdivision independent, with no timers or UI dependencies.</summary>
public sealed class InteractionMotion
{
    private readonly double _minimum, _maximum, _friction, _snapInterval;
    private readonly SpringParameters _springParameters;
    private SpringMotion? _spring;
    public double Position { get; private set; }
    public double Velocity { get; private set; }
    public InteractionMotionPhase Phase { get; private set; }
    public bool IsActive => Phase is InteractionMotionPhase.Inertia or InteractionMotionPhase.Spring;
    private readonly Func<double, double, double, double>? _snapTarget;
    /// <summary>As the main constructor, with <paramref name="snapTarget"/> (position, projected position, velocity) -> rest
    /// position choosing where a release comes to rest (irregular snap points); it takes precedence over snapInterval.</summary>
    public InteractionMotion(double position, double minimum, double maximum, double friction, double snapInterval,
        SpringParameters? springParameters, Func<double, double, double, double>? snapTarget)
        : this(position, minimum, maximum, friction, snapInterval, springParameters) => _snapTarget = snapTarget;
    public InteractionMotion(double position, double minimum, double maximum, double friction = 8,
        double snapInterval = 0, SpringParameters? springParameters = null)
    {
        Finite(position); Finite(minimum); Finite(maximum); Finite(friction); Finite(snapInterval);
        if (maximum < minimum || position < minimum || position > maximum || friction <= 0 || snapInterval < 0)
            throw new ArgumentOutOfRangeException(nameof(position));
        Position = position; _minimum = minimum; _maximum = maximum; _friction = friction; _snapInterval = snapInterval;
        _springParameters = springParameters ?? new SpringParameters(dampingRatio: 1, positionTolerance: .05, velocityTolerance: .5, maximumDuration: TimeSpan.FromSeconds(2));
    }
    private static void Finite(double value) => SpringParameters.Validate(value, -1e12, 1e12, nameof(value));
    private double Clamp(double value) => Math.Min(_maximum, Math.Max(_minimum, value));
    public void BeginDrag() { Phase = InteractionMotionPhase.Drag; _spring = null; Velocity = 0; }
    public void DragTo(double position, double velocity)
    {
        Finite(position); Finite(velocity);
        if (Phase != InteractionMotionPhase.Drag) throw new InvalidOperationException("BeginDrag must own the motion before pointer updates.");
        Position = Clamp(position); Velocity = Position == position ? velocity : 0;
    }
    public void Release(bool inertia = true)
    {
        if (Phase != InteractionMotionPhase.Drag) throw new InvalidOperationException("Only an active drag can be released.");
        if (!inertia) Velocity = 0;
        if (_snapTarget is { } snapTarget)
        {
            var target = snapTarget(Position, Clamp(Position + Velocity / _friction), Velocity);
            SpringTo(double.IsNaN(target) ? Position : Clamp(target));
        }
        else if (_snapInterval > 0)
        {
            var projected = Clamp(Position + Velocity / _friction);
            SpringTo(Clamp(_minimum + Math.Round((projected - _minimum) / _snapInterval, MidpointRounding.AwayFromZero) * _snapInterval));
        }
        else if (Math.Abs(Velocity) >= 5) Phase = InteractionMotionPhase.Inertia;
        else Stop();
    }
    /// <summary>Retarget at the current position and velocity, including an in-flight spring.</summary>
    public void SpringTo(double target)
    {
        Finite(target);
        _spring = new SpringMotion(Position, Clamp(target), _springParameters, Velocity);
        Phase = _spring.IsCompleted ? InteractionMotionPhase.Idle : InteractionMotionPhase.Spring;
        if (Phase == InteractionMotionPhase.Idle) { Position = _spring.Position; Velocity = 0; }
    }
    public bool Advance(TimeSpan delta)
    {
        if (delta < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(delta));
        if (!IsActive || delta == TimeSpan.Zero) return IsActive;
        if (Phase == InteractionMotionPhase.Spring)
        {
            _spring!.Advance(delta); Position = Clamp(_spring.Position); Velocity = _spring.Velocity;
            if (_spring.IsCompleted) Stop();
        }
        else
        {
            var remaining = Math.Log(Math.Max(5, Math.Abs(Velocity)) / 5) / _friction;
            var decay = Math.Exp(-_friction * Math.Min(remaining, delta.TotalSeconds));
            var next = Position + Velocity * (1 - decay) / _friction;
            Position = Clamp(next); Velocity *= decay;
            if (Position != next || delta.TotalSeconds >= remaining) Stop();
        }
        return IsActive;
    }
    public void Stop() { Phase = InteractionMotionPhase.Idle; Velocity = 0; _spring = null; }
}
