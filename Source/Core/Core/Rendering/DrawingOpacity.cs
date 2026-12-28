namespace MicroSugar.Mxui.Rendering;

/// <summary>Shared validation for composited drawing opacity.</summary>
public static class DrawingOpacity
{
    public static void Validate(double opacity)
    {
        if (double.IsNaN(opacity) || double.IsInfinity(opacity) || opacity < 0 || opacity > 1)
            throw new ArgumentOutOfRangeException(nameof(opacity), "Opacity must be between 0 and 1.");
    }
}
