namespace MicroSugar.Mxui.Animations;

/// <summary>Immutable physical parameters. Frequency is Hz; velocity is units per second.</summary>
public sealed class SpringParameters
{
    public double Frequency { get; }
    public double DampingRatio { get; }
    public double PositionTolerance { get; }
    public double VelocityTolerance { get; }
    public TimeSpan MaximumDuration { get; }
    public SpringParameters(double frequency = 3, double dampingRatio = .75, double positionTolerance = .01,
        double velocityTolerance = .01, TimeSpan? maximumDuration = null)
    {
        Validate(frequency, .001, 1000, nameof(frequency)); Validate(dampingRatio, 0, 1000, nameof(dampingRatio));
        Validate(positionTolerance, 1e-12, 1e6, nameof(positionTolerance)); Validate(velocityTolerance, 1e-12, 1e6, nameof(velocityTolerance));
        var duration = maximumDuration ?? TimeSpan.FromSeconds(10);
        if (duration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(maximumDuration));
        Frequency = frequency; DampingRatio = dampingRatio; PositionTolerance = positionTolerance;
        VelocityTolerance = velocityTolerance; MaximumDuration = duration;
    }
    internal static void Validate(double value, double min, double max, string parameter)
    { if (double.IsNaN(value) || double.IsInfinity(value) || value < min || value > max) throw new ArgumentOutOfRangeException(parameter); }
}

/// <summary>Exact damped-oscillator advancement, not Euler substeps or a normalized easing.
/// Retarget preserves position and velocity. No threads, UI objects, callbacks or allocation per step.</summary>
public sealed class SpringMotion
{
    public SpringParameters Parameters { get; }
    public double Position { get; private set; }
    public double Velocity { get; private set; }
    public double Target { get; private set; }
    public bool IsCompleted { get; private set; }
    private double _elapsed;
    public SpringMotion(double position, double target, SpringParameters? parameters = null, double velocity = 0)
    {
        Validate(position); Validate(target); Validate(velocity);
        Parameters = parameters ?? new SpringParameters(); Position = position; Target = target; Velocity = velocity;
        Settle();
    }
    private static void Validate(double value) => SpringParameters.Validate(value, -1e12, 1e12, nameof(value));
    public void Retarget(double target, double? velocity = null)
    {
        Validate(target); if (velocity is { } v) Validate(v);
        if (target == Target && velocity is null) return;
        Target = target; if (velocity is { } initial) Velocity = initial;
        _elapsed = 0; IsCompleted = false; Settle();
    }
    public void Advance(TimeSpan delta)
    {
        if (delta < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(delta));
        if (IsCompleted || delta == TimeSpan.Zero) return;
        var t = Math.Max(0, Math.Min(delta.TotalSeconds, Parameters.MaximumDuration.TotalSeconds - _elapsed));
        var sample = Evaluate(Position, Velocity, Target, Parameters, TimeSpan.FromSeconds(t));
        Position = sample.Position; Velocity = sample.Velocity;
        _elapsed += t; Settle();
    }
    /// <summary>Pure analytic sample. No settling or mutable state; native render workers and
    /// input handoff can evaluate the same physical curve without allocating a motion per frame.</summary>
    public static SpringMotionSample Evaluate(double position, double velocity, double target, SpringParameters parameters, TimeSpan elapsed)
    {
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));
        Validate(position); Validate(velocity); Validate(target);
        if (elapsed < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(elapsed));
        var t = Math.Min(elapsed.TotalSeconds, parameters.MaximumDuration.TotalSeconds);
        var omega = 2 * Math.PI * parameters.Frequency; var z = parameters.DampingRatio;
        var x = position - target; var v = velocity;
        if (Math.Abs(z - 1) < 1e-8)
        {
            var b = v + omega * x; var decay = Math.Exp(-omega * t);
            return new(target + (x + b * t) * decay, (v - omega * b * t) * decay);
        }
        else if (z < 1)
        {
            var decay = Math.Exp(-z * omega * t); var w = omega * Math.Sqrt(1 - z * z);
            var b = (v + z * omega * x) / w; var cos = Math.Cos(w * t); var sin = Math.Sin(w * t);
            return new(target + decay * (x * cos + b * sin),
                decay * ((-z * omega * x + w * b) * cos + (-z * omega * b - w * x) * sin));
        }
        else
        {
            var root = z + Math.Sqrt(z * z - 1); var r1 = -omega / root; var r2 = -omega * root;
            var a = (v - r2 * x) / (r1 - r2); var b = x - a;
            var e1 = Math.Exp(r1 * t); var e2 = Math.Exp(r2 * t);
            return new(target + a * e1 + b * e2, r1 * a * e1 + r2 * b * e2);
        }
    }
    private void Settle()
    {
        if (_elapsed < Parameters.MaximumDuration.TotalSeconds &&
            (Math.Abs(Position - Target) > Parameters.PositionTolerance || Math.Abs(Velocity) > Parameters.VelocityTolerance)) return;
        Position = Target; Velocity = 0; IsCompleted = true;
    }
}

public readonly struct SpringMotionSample
{
    public double Position { get; }
    public double Velocity { get; }
    public SpringMotionSample(double position, double velocity) { Position = position; Velocity = velocity; }
}
