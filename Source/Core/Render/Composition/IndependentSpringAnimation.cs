using MicroSugar.Mxui.Animations;

namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Analytic offset/rotation motion, with a fixed terminal deadline. Unlike a keyframe
/// approximation, initial velocity and retarget handoff are part of this contract. At Duration
/// the value is held at To and velocity becomes zero, independently of UI completion dispatch.</summary>
public sealed class IndependentSpringAnimation
{
    public CompositionProperty<double> Property { get; }
    public double From { get; }
    public double To { get; }
    public double Velocity { get; }
    public SpringParameters Parameters { get; }
    public TimeSpan Delay { get; }
    public bool SettleAtTolerance { get; }
    public TimeSpan TotalDuration => Delay + Parameters.MaximumDuration;
    public IndependentSpringAnimation(CompositionProperty<double> property, double from, double to,
        SpringParameters? parameters = null, double velocity = 0) : this(property, from, to, parameters, velocity, TimeSpan.Zero) { }
    public IndependentSpringAnimation(CompositionProperty<double> property, double from, double to,
        SpringParameters? parameters, double velocity, TimeSpan delay) : this(property, from, to, parameters, velocity, delay, false) { }
    public IndependentSpringAnimation(CompositionProperty<double> property, double from, double to,
        SpringParameters? parameters, double velocity, TimeSpan delay, bool settleAtTolerance)
    {
        if (property != CompositionVisual.OffsetXProperty && property != CompositionVisual.OffsetYProperty && property != CompositionVisual.RotationAngleProperty && property != CompositionVisual.OpacityProperty)
            throw new NotSupportedException("Natural motion supports translation, rotation and clamped opacity. Scale needs a positive-domain motion contract.");
        if (property == CompositionVisual.OpacityProperty)
        { if (double.IsNaN(from) || Math.Abs(from) > 1e8) throw new ArgumentOutOfRangeException(nameof(from)); }
        else IndependentDoubleAnimation.ValidateValue(property, from);
        IndependentDoubleAnimation.ValidateValue(property, to);
        Parameters = parameters ?? new SpringParameters(maximumDuration: TimeSpan.FromSeconds(2));
        if (delay < TimeSpan.Zero || delay.Ticks > long.MaxValue - Parameters.MaximumDuration.Ticks) throw new ArgumentOutOfRangeException(nameof(delay));
        Delay = delay;
        SettleAtTolerance = settleAtTolerance;
        // Energy bounds the entire trajectory, including undamped motion and interruption.
        var amplitude = Math.Abs(from - to) + Math.Abs(velocity) / (2 * Math.PI * Parameters.Frequency);
        if (double.IsNaN(amplitude) || double.IsInfinity(amplitude) || amplitude + Math.Abs(to) > 1e8)
            throw new ArgumentOutOfRangeException(nameof(velocity));
        Property = property; From = from; To = to; Velocity = velocity;
    }
    public SpringMotionSample Sample(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(elapsed));
        if (elapsed < Delay) return new(From, Velocity);
        return elapsed >= TotalDuration ? new(To, 0) : SpringMotion.Evaluate(From, Velocity, To, Parameters, elapsed - Delay);
    }
    /// <summary>Opacity is clamped only at display; retargeting preserves the physical state.</summary>
    public double DisplayValue(TimeSpan elapsed)
    { var value = Sample(elapsed).Position; return Property == CompositionVisual.OpacityProperty ? Math.Max(0, Math.Min(1, value)) : value; }
}

/// <summary>Optional exact physical consumer. Other clocks may use bounded key frames.</summary>
public interface IRenderSurfaceIndependentSpringFeature : IRenderSurfaceFeature
{
    IIndependentSpringAnimation StartSpring(IIndependentCompositionLayer layer, IndependentSpringAnimation request);
}
public interface IIndependentSpringAnimation : IIndependentCompositionAnimation
{
    /// <summary>Sample the current native timeline and replace its destination, preserving
    /// position, velocity, pause state and cancellation baseline. UI-thread only.</summary>
    void Retarget(double target);
}
public interface IIndependentSpringStateAnimation : IIndependentSpringAnimation
{
    SpringMotionSample CurrentState { get; }
    /// <summary>Unconsumed delay from the same native clock; shared handoff must not restart it.</summary>
    TimeSpan RemainingDelay { get; }
}
public interface IIndependentSpringStateCapabilitiesProvider
{
    bool SupportsContinuousSpringState { get; }
}

/// <summary>Per-layer forwarding for registered/deferred trees. Feature negotiation still
/// requires IRenderSurfaceIndependentSpringFeature before creating any resource.</summary>
public interface IIndependentCompositionSpringLayer : IIndependentCompositionLayer
{
    IIndependentSpringAnimation StartSpring(IndependentSpringAnimation request);
}
