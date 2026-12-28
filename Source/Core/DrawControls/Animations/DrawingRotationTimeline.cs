using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Interpolates angle in radians, not matrix coefficients. Supports full turns without singular midpoints.</summary>
public sealed class DrawingRotationTimeline
{
    private readonly DrawingDoubleTimeline _angle;
    public TimeSpan TotalDuration => _angle.TotalDuration;
    public TimeSpan Delay => _angle.Delay;
    public bool IsInfinite => _angle.IsInfinite;
    public DrawingRotationTimeline(double fromRadians, double toRadians, TimeSpan duration,
        TimeSpan delay = default, int repeatCount = 1, bool autoReverse = false,
        DrawingEasing easing = DrawingEasing.Linear, IAnimationEasing? easingFunction = null)
        => _angle = new(fromRadians, toRadians, duration, delay, repeatCount, autoReverse, easing, easingFunction);
    public DrawingTransform Evaluate(TimeSpan elapsed) => DrawingTransform.Rotation(_angle.Evaluate(elapsed));
}
