namespace MicroSugar.Mxui.Rendering;

/// <summary>Affine logical-coordinate transform: x' = M11*x + M21*y + OffsetX,
/// y' = M12*x + M22*y + OffsetY. Default(struct) is singular, not identity.</summary>
public readonly struct DrawingTransform
{
    public double M11 { get; }
    public double M12 { get; }
    public double M21 { get; }
    public double M22 { get; }
    public double OffsetX { get; }
    public double OffsetY { get; }
    public bool IsIdentity => M11 == 1 && M12 == 0 && M21 == 0 && M22 == 1 && OffsetX == 0 && OffsetY == 0;
    public DrawingTransform(double m11, double m12, double m21, double m22, double offsetX, double offsetY)
    {
        M11 = m11; M12 = m12; M21 = m21; M22 = m22; OffsetX = offsetX; OffsetY = offsetY;
        Validate();
    }
    public static DrawingTransform Identity { get; } = new(1, 0, 0, 1, 0, 0);
    public static DrawingTransform Translation(double x, double y) => new(1, 0, 0, 1, x, y);
    public static DrawingTransform Scaling(double x, double y) => new(x, 0, 0, y, 0, 0);
    public static DrawingTransform Skew(double xRadians, double yRadians)
        => new(1, Math.Tan(yRadians), Math.Tan(xRadians), 1, 0, 0);
    /// <summary>Radians; positive angles rotate clockwise in the default y-down coordinate system.</summary>
    public static DrawingTransform Rotation(double radians)
        => new(Math.Cos(radians), Math.Sin(radians), -Math.Sin(radians), Math.Cos(radians), 0, 0);
    public DrawingTransform Concat(DrawingTransform next)
    {
        Validate(); next.Validate();
        // Layout predominantly concatenates translations. Its unit linear
        // part preserves these coefficients; the constructor still validates
        // calculated offsets (including overflow) before publishing a result.
        if (next.M11 == 1 && next.M12 == 0 && next.M21 == 0 && next.M22 == 1)
            return new(M11, M12, M21, M22,
                M11 * next.OffsetX + M21 * next.OffsetY + OffsetX,
                M12 * next.OffsetX + M22 * next.OffsetY + OffsetY);
        return new(M11 * next.M11 + M21 * next.M12, M12 * next.M11 + M22 * next.M12,
            M11 * next.M21 + M21 * next.M22, M12 * next.M21 + M22 * next.M22,
            M11 * next.OffsetX + M21 * next.OffsetY + OffsetX,
            M12 * next.OffsetX + M22 * next.OffsetY + OffsetY);
    }
    public Point TransformPoint(Point point)
        => new(M11 * point.X + M21 * point.Y + OffsetX, M12 * point.X + M22 * point.Y + OffsetY);
    /// <summary>Inverse affine transform. Rejects inverses that cannot be represented as a valid transform.</summary>
    public DrawingTransform Inverse()
    {
        Validate();
        var determinant = M11 * M22 - M12 * M21;
        var m11 = M22 / determinant;
        var m12 = -M12 / determinant;
        var m21 = -M21 / determinant;
        var m22 = M11 / determinant;
        return new DrawingTransform(m11, m12, m21, m22,
            -(m11 * OffsetX + m21 * OffsetY), -(m12 * OffsetX + m22 * OffsetY));
    }
    public void Validate()
    {
        // A translation's four exact coefficients already prove finite unit
        // determinant. Do not repeat the general six-coefficient proof at
        // every layout wrapper; offsets retain the same finite requirement.
        if (M11 == 1 && M12 == 0 && M21 == 0 && M22 == 1 && Finite(OffsetX) && Finite(OffsetY)) return;
        var determinant = M11 * M22 - M12 * M21;
        if (!Finite(M11) || !Finite(M12) || !Finite(M21) || !Finite(M22) || !Finite(OffsetX) || !Finite(OffsetY) ||
            !Finite(determinant) || determinant == 0)
            throw new ArgumentOutOfRangeException("transform", "Transform must be finite and nonsingular within the backend's numeric range.");
    }
    private static bool Finite(double v) => v >= -double.MaxValue && v <= double.MaxValue;
}
