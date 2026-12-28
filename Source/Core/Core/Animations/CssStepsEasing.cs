namespace MicroSugar.Mxui.Animations;

public enum CssStepPosition { JumpStart, JumpEnd, JumpNone, JumpBoth }

/// <summary>CSS step timing, including the jump-none and jump-both discontinuities.</summary>
public sealed class CssStepsEasing : IAnimationEasing
{
    public int Steps { get; }
    public CssStepPosition Position { get; }
    public CssStepsEasing(int steps, CssStepPosition position = CssStepPosition.JumpEnd)
    {
        if (steps < 1 || steps == 1 && position == CssStepPosition.JumpNone || !Enum.IsDefined(typeof(CssStepPosition), position))
            throw new ArgumentOutOfRangeException(nameof(steps));
        Steps = steps; Position = position;
    }
    public double Ease(double progress)
    {
        var jumps = Steps + (Position == CssStepPosition.JumpBoth ? 1 : Position == CssStepPosition.JumpNone ? -1 : 0);
        var step = Math.Floor(progress * Steps) + (Position is CssStepPosition.JumpStart or CssStepPosition.JumpBoth ? 1 : 0);
        return Math.Max(0, Math.Min(1, step / jumps));
    }
}
