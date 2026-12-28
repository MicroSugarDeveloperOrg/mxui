using MicroSugar.Mxui.Animations;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Auto keeps short feedback on the shared scene clock: a layer has to be drawn and shown before it can move,
/// and that takes about as long as the animation itself. The only place that decides this, for every platform.</summary>
internal static class DrawingShortAnimation
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(.3);

    /// <summary>Why this group stays shared, or null when it may be played independently. The longest animation decides for
    /// the whole group. Repeats and reversals count, the delay does not, and endless playback is never short.</summary>
    internal static string? SharedReason(DrawingAnimationMode mode, IReadOnlyList<DrawingStyleAnimation>? declarations)
    {
        if (mode != DrawingAnimationMode.Auto || declarations is null || declarations.Count == 0) return null;
        for (var index = 0; index < declarations.Count; index++)
            if (declarations[index] is not { } declaration || !IsShort(declaration)) return null;
        return "Auto plays animations of up to 0.3 seconds on the shared scene clock; a layer would only start them later.";
    }

    private static bool IsShort(DrawingStyleAnimation declaration)
    {
        if (declaration.SpringRequest is { } spring) return SettlesInTime(spring.From, spring.Velocity, spring.To, spring.Parameters);
        if (declaration.IndependentTimeline is { } value) return !value.IsInfinite && value.TotalDuration - value.Delay <= Limit;
        if (declaration.TransformTimeline is { } transform) return !transform.IsInfinite && transform.TotalDuration - transform.Delay <= Limit;
        return false; // Never offloaded; the offload plan explains why.
    }

    // The same end condition as SpringMotion, at the rate of a 120 Hz display.
    private static bool SettlesInTime(double from, double velocity, double to, SpringParameters parameters)
    {
        if (parameters.MaximumDuration <= Limit) return true;
        for (var step = 0; step <= 36; step++)
        {
            var sample = SpringMotion.Evaluate(from, velocity, to, parameters, TimeSpan.FromTicks(Limit.Ticks * step / 36));
            if (Math.Abs(sample.Position - to) <= parameters.PositionTolerance && Math.Abs(sample.Velocity) <= parameters.VelocityTolerance) return true;
        }
        return false;
    }
}
