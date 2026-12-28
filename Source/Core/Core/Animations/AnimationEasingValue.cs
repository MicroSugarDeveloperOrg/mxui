namespace MicroSugar.Mxui.Animations;

public static class AnimationEasingValue
{
    public static double Sample(IAnimationEasing easing, double progress)
    {
        var value = easing.Ease(progress);
        if (double.IsNaN(value) || double.IsInfinity(value)) throw new InvalidOperationException("Easing must return a finite value.");
        return Math.Max(0, Math.Min(1, value));
    }
}
