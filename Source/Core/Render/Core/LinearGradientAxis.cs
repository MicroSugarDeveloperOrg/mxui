using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Resolved logical endpoints for a linear brush within one explicit fill bounds.</summary>
public sealed class LinearGradientAxis
{
    public Point Start { get; }
    public Point End { get; }

    private LinearGradientAxis(Point start, Point end)
    {
        Start = start;
        End = end;
    }

    /// <summary>Converts the brush's relative endpoints into logical drawing coordinates.</summary>
    public static LinearGradientAxis Resolve(Rect bounds, LinearGradientBrush gradient)
    {
        if (gradient is null) throw new ArgumentNullException(nameof(gradient));
        Validate(bounds);
        return new LinearGradientAxis(
            new Point(bounds.X + bounds.Width * gradient.StartPoint.X, bounds.Y + bounds.Height * gradient.StartPoint.Y),
            new Point(bounds.X + bounds.Width * gradient.EndPoint.X, bounds.Y + bounds.Height * gradient.EndPoint.Y));
    }

    private static void Validate(Rect bounds)
    {
        if (!Finite(bounds.X) || !Finite(bounds.Y) || !Finite(bounds.Width) || !Finite(bounds.Height) ||
            !Finite(bounds.Right) || !Finite(bounds.Bottom) || bounds.Width < 0 || bounds.Height < 0)
            throw new ArgumentOutOfRangeException(nameof(bounds));
    }

    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
