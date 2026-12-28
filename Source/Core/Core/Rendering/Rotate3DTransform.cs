using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Standard Rotate3DTransform: rotates the element's plane about the X, then Y, then Z axis (degrees) around
/// (CenterX, CenterY, CenterZ), then applies perspective with viewer distance <see cref="Depth"/> (0 = none). Only
/// drawing and hit testing are affected, never layout. A rotation about Z alone stays an ordinary affine transform.
/// </summary>
public sealed class Rotate3DTransform : Transform
{
    public static readonly BindableProperty<Rotate3DTransform, double> AngleXProperty = Create(nameof(AngleX));
    public static readonly BindableProperty<Rotate3DTransform, double> AngleYProperty = Create(nameof(AngleY));
    public static readonly BindableProperty<Rotate3DTransform, double> AngleZProperty = Create(nameof(AngleZ));
    public static readonly BindableProperty<Rotate3DTransform, double> CenterXProperty = Create(nameof(CenterX));
    public static readonly BindableProperty<Rotate3DTransform, double> CenterYProperty = Create(nameof(CenterY));
    public static readonly BindableProperty<Rotate3DTransform, double> CenterZProperty = Create(nameof(CenterZ));
    public static readonly BindableProperty<Rotate3DTransform, double> DepthProperty = Create(nameof(Depth));
    private static BindableProperty<Rotate3DTransform, double> Create(string name)
        => BindableProperty<Rotate3DTransform, double>.Create(name, 0d, validateValue: static (_, v) => Finite(v));

    public Rotate3DTransform() { }
    public Rotate3DTransform(double angleX, double angleY, double angleZ, double centerX, double centerY, double centerZ, double depth)
    {
        AngleX = angleX; AngleY = angleY; AngleZ = angleZ; CenterX = centerX; CenterY = centerY; CenterZ = centerZ; Depth = depth;
    }

    public double AngleX { get => GetValue(AngleXProperty); set => SetValue(AngleXProperty, value); }
    public double AngleY { get => GetValue(AngleYProperty); set => SetValue(AngleYProperty, value); }
    public double AngleZ { get => GetValue(AngleZProperty); set => SetValue(AngleZProperty, value); }
    public double CenterX { get => GetValue(CenterXProperty); set => SetValue(CenterXProperty, value); }
    public double CenterY { get => GetValue(CenterYProperty); set => SetValue(CenterYProperty, value); }
    public double CenterZ { get => GetValue(CenterZProperty); set => SetValue(CenterZProperty, value); }
    /// <summary>Distance from the viewer to the z = 0 plane; 0 disables perspective.</summary>
    public double Depth { get => GetValue(DepthProperty); set => SetValue(DepthProperty, value); }

    public override bool IsProjective => AngleX % 360 != 0 || AngleY % 360 != 0;
    public override DrawingTransform Value
        => !IsProjective && ProjectiveValue.TryGetAffine(out var affine) ? affine : DrawingTransform.Identity;
    public override DrawingProjectiveTransform ProjectiveValue
        => Compute(AngleX, AngleY, AngleZ, CenterX, CenterY, CenterZ, Depth);

    /// <summary>The element-plane homography of the standard 4×4 matrix (rows / columns 1, 2 and 4).</summary>
    public static DrawingProjectiveTransform Compute(double angleX, double angleY, double angleZ, double centerX, double centerY, double centerZ, double depth)
    {
        const double radians = Math.PI / 180;
        double cx = Math.Cos(angleX * radians), sx = Math.Sin(angleX * radians);
        double cy = Math.Cos(angleY * radians), sy = Math.Sin(angleY * radians);
        double cz = Math.Cos(angleZ * radians), sz = Math.Sin(angleZ * radians);
        // Row-vector rotations (X, then Y, then Z): Rx = [1 0 0; 0 cx sx; 0 -sx cx], Ry = [cy 0 -sy; 0 1 0; sy 0 cy],
        // Rz = [cz sz 0; -sz cz 0; 0 0 1]; R = Rx · Ry · Rz.
        // Rx · Ry
        double a11 = cy, a12 = 0, a13 = -sy;
        double a21 = sx * sy, a22 = cx, a23 = sx * cy;
        double a31 = cx * sy, a32 = -sx, a33 = cx * cy;
        // (Rx · Ry) · Rz
        double r11 = a11 * cz - a12 * sz, r12 = a11 * sz + a12 * cz, r13 = a13;
        double r21 = a21 * cz - a22 * sz, r22 = a21 * sz + a22 * cz, r23 = a23;
        double r31 = a31 * cz - a32 * sz, r32 = a31 * sz + a32 * cz, r33 = a33;
        // Point (x, y, 0): q = (x - cX, y - cY, -cZ); s = q · R + c; w = 1 - s.z / depth.
        var ox = -centerX * r11 - centerY * r21 - centerZ * r31 + centerX;
        var oy = -centerX * r12 - centerY * r22 - centerZ * r32 + centerY;
        var oz = -centerX * r13 - centerY * r23 - centerZ * r33 + centerZ;
        var p = depth == 0 ? 0 : -1 / depth;
        return new DrawingProjectiveTransform(r11, r12, r13 * p, r21, r22, r23 * p, ox, oy, 1 + oz * p);
    }
}
