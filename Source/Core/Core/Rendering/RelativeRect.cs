namespace MicroSugar.Mxui.Rendering;

/// <summary>A rectangle in local pixels or as fractions of a reference rectangle (standard RelativeRect).</summary>
public readonly struct RelativeRect : IEquatable<RelativeRect>
{
    public double X { get; }
    public double Y { get; }
    public double Width { get; }
    public double Height { get; }
    public RelativeUnit Unit { get; }
    /// <summary>The whole reference rectangle (0, 0, 100%, 100%).</summary>
    public static RelativeRect Fill => new(0, 0, 1, 1, RelativeUnit.Relative);

    public RelativeRect(double x, double y, double width, double height, RelativeUnit unit)
    {
        if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y) ||
            double.IsNaN(width) || double.IsInfinity(width) || width < 0 || double.IsNaN(height) || double.IsInfinity(height) || height < 0)
            throw new ArgumentOutOfRangeException(nameof(width), "A relative rectangle needs finite coordinates and a non-negative size.");
        if (unit is not RelativeUnit.Absolute and not RelativeUnit.Relative) throw new ArgumentOutOfRangeException(nameof(unit));
        X = x; Y = y; Width = width; Height = height; Unit = unit;
    }

    /// <summary>The rectangle in the coordinates of <paramref name="reference"/>.</summary>
    public Rect ToPixels(Rect reference) => Unit == RelativeUnit.Absolute ? new Rect(X, Y, Width, Height)
        : new Rect(reference.X + X * reference.Width, reference.Y + Y * reference.Height, Width * reference.Width, Height * reference.Height);

    public bool Equals(RelativeRect other) => X.Equals(other.X) && Y.Equals(other.Y) && Width.Equals(other.Width) && Height.Equals(other.Height) && Unit == other.Unit;
    public override bool Equals(object? obj) => obj is RelativeRect other && Equals(other);
    public override int GetHashCode()
    { unchecked { return ((((X.GetHashCode() * 31 + Y.GetHashCode()) * 31 + Width.GetHashCode()) * 31 + Height.GetHashCode()) * 31) + (int)Unit; } }
    public static bool operator ==(RelativeRect left, RelativeRect right) => left.Equals(right);
    public static bool operator !=(RelativeRect left, RelativeRect right) => !left.Equals(right);
    public override string ToString() => Unit == RelativeUnit.Relative ? $"{X * 100}%,{Y * 100}%,{Width * 100}%,{Height * 100}%" : $"{X},{Y},{Width},{Height}";
}
