namespace MicroSugar.Mxui.Media;

/// <summary>How a gradient brush continues beyond its first and last stop (standard GradientSpreadMethod).</summary>
public enum GradientSpreadMethod
{
    /// <summary>The end colours extend to the edges (default).</summary>
    Pad,
    /// <summary>The gradient repeats mirrored, in alternating directions.</summary>
    Reflect,
    /// <summary>The gradient repeats in the same direction.</summary>
    Repeat
}
