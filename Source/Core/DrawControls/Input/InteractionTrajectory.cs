using MicroSugar.Mxui.Animations;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>One released value as a function of time: friction, then a spring at a limit or a snap point. Because every
/// moment can be calculated, the same curve drives shared frames and independent key frames.</summary>
internal sealed class InteractionTrajectory
{
    private const double RestVelocity = 5, Step = 1d / 120, MaximumDuration = 10;
    internal static readonly SpringParameters Spring = new(dampingRatio: 1, positionTolerance: .05, velocityTolerance: .5);
    private readonly double _start, _velocity, _friction, _slide, _springStart, _springVelocity, _target;
    private readonly SpringParameters _spring;

    internal double Duration { get; }
    internal double End { get; }

    private InteractionTrajectory(double start, double velocity, double friction, double slide, bool spring,
        double springStart, double springVelocity, double target, SpringParameters parameters)
    {
        _start = start; _velocity = velocity; _friction = friction; _slide = slide;
        _springStart = springStart; _springVelocity = springVelocity; _target = target; _spring = parameters;
        if (!spring) { Duration = slide; End = Slide(slide).Position; return; }
        End = target;
        var time = 0d;
        while (time < MaximumDuration)
        {
            var sample = SpringMotion.Evaluate(springStart, springVelocity, target, parameters, TimeSpan.FromSeconds(time));
            if (Math.Abs(sample.Position - target) <= parameters.PositionTolerance && Math.Abs(sample.Velocity) <= parameters.VelocityTolerance) break;
            time += Step;
        }
        Duration = slide + time;
    }

    internal static InteractionTrajectory To(double position, double velocity, double target, SpringParameters? spring = null)
        => new(position, velocity, 1, 0, true, position, velocity, target, spring ?? Spring);

    /// <summary>Slide until friction or a limit ends the movement. Past a limit, or with speed left there, spring back to it.</summary>
    internal static InteractionTrajectory Release(double position, double velocity, double minimum, double maximum, double friction, bool overpan)
    {
        if (position < minimum || position > maximum) return To(position, velocity, position < minimum ? minimum : maximum);
        if (Math.Abs(velocity) < RestVelocity) return new(position, 0, friction, 0, false, 0, 0, 0, Spring);
        var rest = Math.Log(Math.Abs(velocity) / RestVelocity) / friction;
        var limit = velocity > 0 ? maximum : minimum;
        var left = 1 - (limit - position) * friction / velocity;
        if (left <= 0 || -Math.Log(left) / friction >= rest) return new(position, velocity, friction, rest, false, 0, 0, 0, Spring);
        var hit = -Math.Log(left) / friction;
        return new(position, velocity, friction, hit, overpan, limit, velocity * left, limit, Spring);
    }

    /// <summary>Where friction alone would bring the value.</summary>
    internal static double Project(double position, double velocity, double friction) => position + velocity / friction;

    private SpringMotionSample Slide(double time)
    {
        var decay = Math.Exp(-_friction * time);
        return new(_start + _velocity * (1 - decay) / _friction, _velocity * decay);
    }

    internal SpringMotionSample At(double time)
        => time >= Duration ? new(End, 0) : time < _slide ? Slide(time)
            : SpringMotion.Evaluate(_springStart, _springVelocity, _target, _spring, TimeSpan.FromSeconds(time - _slide));
}

/// <summary>Resistance past a limit: the farther the pull, the less it moves.</summary>
internal static class InteractionOverpan
{
    private const double Stiffness = .55;
    internal static double Show(double value, double minimum, double maximum, double extent)
        => value < minimum ? minimum - Resist(minimum - value, extent) : value > maximum ? maximum + Resist(value - maximum, extent) : value;
    /// <summary>The unresisted value that shows as <paramref name="value"/>, to take hold of it without a jump.</summary>
    internal static double Grab(double value, double minimum, double maximum, double extent)
        => value < minimum ? minimum - Release(minimum - value, extent) : value > maximum ? maximum + Release(value - maximum, extent) : value;
    private static double Resist(double distance, double extent) => extent * (1 - 1 / (distance * Stiffness / extent + 1));
    private static double Release(double distance, double extent) => extent / Stiffness * (1 / (1 - Math.Min(.999, distance / extent)) - 1);
}
