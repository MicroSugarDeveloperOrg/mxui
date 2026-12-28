namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Planar projective transform (3×3 homography) in the same row-vector convention as <see cref="DrawingTransform"/>:
/// x' = (M11·x + M21·y + M31) / w, y' = (M12·x + M22·y + M32) / w, w = M13·x + M23·y + M33.
/// It is what a 3D rotation with perspective does to an element's plane (z = 0). Points with w ≤ 0 lie behind the
/// viewer and are reported as unmappable. Default(struct) is singular, not identity.
/// </summary>
public readonly struct DrawingProjectiveTransform : IEquatable<DrawingProjectiveTransform>
{
    /// <summary>Smallest w treated as in front of the viewer.</summary>
    public const double MinimumW = 1e-7;
    public double M11 { get; }
    public double M12 { get; }
    public double M13 { get; }
    public double M21 { get; }
    public double M22 { get; }
    public double M23 { get; }
    public double M31 { get; }
    public double M32 { get; }
    public double M33 { get; }

    public DrawingProjectiveTransform(double m11, double m12, double m13, double m21, double m22, double m23, double m31, double m32, double m33)
    {
        if (!Finite(m11) || !Finite(m12) || !Finite(m13) || !Finite(m21) || !Finite(m22) || !Finite(m23) || !Finite(m31) || !Finite(m32) || !Finite(m33))
            throw new ArgumentOutOfRangeException(nameof(m11), "Projective transform components must be finite.");
        M11 = m11; M12 = m12; M13 = m13; M21 = m21; M22 = m22; M23 = m23; M31 = m31; M32 = m32; M33 = m33;
    }

    public static DrawingProjectiveTransform Identity => new(1, 0, 0, 0, 1, 0, 0, 0, 1);
    public static DrawingProjectiveTransform FromAffine(DrawingTransform value)
        => new(value.M11, value.M12, 0, value.M21, value.M22, 0, value.OffsetX, value.OffsetY, 1);

    /// <summary>No perspective components: equivalent to an affine transform (possibly singular).</summary>
    public bool IsAffine => M13 == 0 && M23 == 0 && M33 != 0;
    public bool IsIdentity => M11 == 1 && M12 == 0 && M13 == 0 && M21 == 0 && M22 == 1 && M23 == 0 && M31 == 0 && M32 == 0 && M33 == 1;
    public double Determinant => M11 * (M22 * M33 - M23 * M32) - M12 * (M21 * M33 - M23 * M31) + M13 * (M21 * M32 - M22 * M31);

    /// <summary>The affine equivalent when <see cref="IsAffine"/> and nonsingular.</summary>
    public bool TryGetAffine(out DrawingTransform value)
    {
        value = default;
        if (!IsAffine) return false;
        double m11 = M11 / M33, m12 = M12 / M33, m21 = M21 / M33, m22 = M22 / M33;
        var determinant = m11 * m22 - m12 * m21;
        if (determinant == 0 || !Finite(determinant)) return false;
        value = new DrawingTransform(m11, m12, m21, m22, M31 / M33, M32 / M33);
        return true;
    }

    /// <summary>This transform applied after <paramref name="next"/> (same order as <see cref="DrawingTransform.Concat"/>).</summary>
    public DrawingProjectiveTransform Concat(DrawingProjectiveTransform next)
    {
        // Row vectors: p' = p · next · this.
        var a = next; var b = this;
        return new(
            a.M11 * b.M11 + a.M12 * b.M21 + a.M13 * b.M31, a.M11 * b.M12 + a.M12 * b.M22 + a.M13 * b.M32, a.M11 * b.M13 + a.M12 * b.M23 + a.M13 * b.M33,
            a.M21 * b.M11 + a.M22 * b.M21 + a.M23 * b.M31, a.M21 * b.M12 + a.M22 * b.M22 + a.M23 * b.M32, a.M21 * b.M13 + a.M22 * b.M23 + a.M23 * b.M33,
            a.M31 * b.M11 + a.M32 * b.M21 + a.M33 * b.M31, a.M31 * b.M12 + a.M32 * b.M22 + a.M33 * b.M32, a.M31 * b.M13 + a.M32 * b.M23 + a.M33 * b.M33);
    }
    public DrawingProjectiveTransform Concat(DrawingTransform next) => Concat(FromAffine(next));

    /// <summary>
    /// For backends compositing a captured layer: the device-space homography that maps a layer pixel (u, v) — the layer
    /// placed at device (<paramref name="layerX"/>, <paramref name="layerY"/>) — to its projected device position, given
    /// the device transform <paramref name="device"/> that was current when the projection was pushed
    /// (device ∘ this ∘ device⁻¹ ∘ translate(layer)).
    /// </summary>
    public DrawingProjectiveTransform ToDeviceComposite(DrawingTransform device, double layerX = 0, double layerY = 0)
        => FromAffine(device).Concat(this).Concat(device.Inverse()).Concat(DrawingTransform.Translation(layerX, layerY));
    /// <summary>Row-major values in the column-vector convention used by Skia, Android and CoreGraphics-style 3×3 APIs:
    /// [scaleX, skewX, transX, skewY, scaleY, transY, persp0, persp1, persp2].</summary>
    public float[] ToNativeMatrixValues() => new[] { (float)M11, (float)M21, (float)M31, (float)M12, (float)M22, (float)M32, (float)M13, (float)M23, (float)M33 };

    /// <summary>Homogeneous w of a point; ≤ 0 means behind the viewer.</summary>
    public double W(Point point) => M13 * point.X + M23 * point.Y + M33;

    public bool TryTransformPoint(Point point, out Point result)
    {
        var w = W(point);
        if (!(w > MinimumW)) { result = default; return false; }
        result = new Point((M11 * point.X + M21 * point.Y + M31) / w, (M12 * point.X + M22 * point.Y + M32) / w);
        return Finite(result.X) && Finite(result.Y);
    }

    /// <summary>Maps a projected point back to the source plane; false when singular or when the source point would lie
    /// behind the viewer.</summary>
    public bool TryUnproject(Point projected, out Point source)
    {
        source = default;
        if (!TryInvert(out var inverse)) return false;
        var w = inverse.M13 * projected.X + inverse.M23 * projected.Y + inverse.M33;
        if (w == 0 || !Finite(w)) return false;
        source = new Point((inverse.M11 * projected.X + inverse.M21 * projected.Y + inverse.M31) / w, (inverse.M12 * projected.X + inverse.M22 * projected.Y + inverse.M32) / w);
        return Finite(source.X) && Finite(source.Y) && W(source) > MinimumW;
    }

    public bool TryInvert(out DrawingProjectiveTransform inverse)
    {
        var determinant = Determinant;
        if (determinant == 0 || !Finite(determinant) || Math.Abs(determinant) < 1e-12 * Scale()) { inverse = default; return false; }
        var r = 1 / determinant;
        double i11 = (M22 * M33 - M23 * M32) * r, i12 = (M13 * M32 - M12 * M33) * r, i13 = (M12 * M23 - M13 * M22) * r;
        double i21 = (M23 * M31 - M21 * M33) * r, i22 = (M11 * M33 - M13 * M31) * r, i23 = (M13 * M21 - M11 * M23) * r;
        double i31 = (M21 * M32 - M22 * M31) * r, i32 = (M12 * M31 - M11 * M32) * r, i33 = (M11 * M22 - M12 * M21) * r;
        if (!Finite(i11) || !Finite(i12) || !Finite(i13) || !Finite(i21) || !Finite(i22) || !Finite(i23) || !Finite(i31) || !Finite(i32) || !Finite(i33))
        { inverse = default; return false; }
        inverse = new(i11, i12, i13, i21, i22, i23, i31, i32, i33);
        return true;
    }

    /// <summary>Axis-aligned bounds of a projected rectangle; false when any corner is behind the viewer.</summary>
    public bool TryTransformBounds(Rect rect, out Rect bounds)
    {
        bounds = default;
        if (!TryTransformPoint(new Point(rect.Left, rect.Top), out var a) || !TryTransformPoint(new Point(rect.Right, rect.Top), out var b) ||
            !TryTransformPoint(new Point(rect.Left, rect.Bottom), out var c) || !TryTransformPoint(new Point(rect.Right, rect.Bottom), out var d)) return false;
        var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)); var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        bounds = new Rect(left, top, Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)) - left, Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y)) - top);
        return true;
    }

    private double Scale()
    {
        var m = Math.Max(Math.Max(Math.Abs(M11), Math.Abs(M12)), Math.Max(Math.Abs(M21), Math.Abs(M22)));
        m = Math.Max(m, Math.Max(Math.Abs(M33), Math.Max(Math.Abs(M13), Math.Abs(M23))));
        return m * m * m;
    }
    public bool Equals(DrawingProjectiveTransform other)
        => M11 == other.M11 && M12 == other.M12 && M13 == other.M13 && M21 == other.M21 && M22 == other.M22 && M23 == other.M23 &&
           M31 == other.M31 && M32 == other.M32 && M33 == other.M33;
    public override bool Equals(object? obj) => obj is DrawingProjectiveTransform other && Equals(other);
    public override int GetHashCode()
    {
        unchecked
        {
            var hash = M11.GetHashCode();
            hash = hash * 31 + M12.GetHashCode(); hash = hash * 31 + M13.GetHashCode(); hash = hash * 31 + M21.GetHashCode();
            hash = hash * 31 + M22.GetHashCode(); hash = hash * 31 + M23.GetHashCode(); hash = hash * 31 + M31.GetHashCode();
            hash = hash * 31 + M32.GetHashCode(); return hash * 31 + M33.GetHashCode();
        }
    }
    public static bool operator ==(DrawingProjectiveTransform left, DrawingProjectiveTransform right) => left.Equals(right);
    public static bool operator !=(DrawingProjectiveTransform left, DrawingProjectiveTransform right) => !left.Equals(right);
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
