namespace MicroSugar.Mxui.Rendering;

public enum RelativeUnit { Absolute, Relative }

/// <summary>A local pixel point or a fraction of the arranged size.</summary>
public readonly struct RelativePoint
{
    public double X { get; }
    public double Y { get; }
    public RelativeUnit Unit { get; }
    public static RelativePoint TopLeft => new(0, 0, RelativeUnit.Relative);
    public static RelativePoint Center => new(.5, .5, RelativeUnit.Relative);
    public static RelativePoint BottomRight => new(1, 1, RelativeUnit.Relative);
    public RelativePoint(double x, double y, RelativeUnit unit = RelativeUnit.Absolute)
    {
        if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y) ||
            unit is not (RelativeUnit.Absolute or RelativeUnit.Relative)) throw new ArgumentOutOfRangeException(nameof(x));
        X = x; Y = y; Unit = unit;
    }
    public Point ToPixels(Size size) => Unit == RelativeUnit.Relative ? new Point(X * size.Width, Y * size.Height) : new Point(X, Y);
}
