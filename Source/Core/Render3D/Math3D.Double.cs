using System.Numerics;

namespace MicroSugar.Mxui.Rendering.ThreeD;

/// <summary>Double-precision 3D vector for industrial world-scale coordinates and kinematics.</summary>
public readonly struct Vector3d(double x, double y, double z) : IEquatable<Vector3d>
{
    public double X { get; } = x;
    public double Y { get; } = y;
    public double Z { get; } = z;

    public static Vector3d Zero => default;
    public static Vector3d One => new(1, 1, 1);
    public static Vector3d UnitX => new(1, 0, 0);
    public static Vector3d UnitY => new(0, 1, 0);
    public static Vector3d UnitZ => new(0, 0, 1);

    public bool IsFinite => IsFiniteScalar(X) && IsFiniteScalar(Y) && IsFiniteScalar(Z);
    public double LengthSquared => X * X + Y * Y + Z * Z;
    public double Length => Math.Sqrt(LengthSquared);

    public Vector3 ToVector3() => new((float)X, (float)Y, (float)Z);
    public static Vector3d FromVector3(Vector3 v) => new(v.X, v.Y, v.Z);

    public static double Dot(Vector3d a, Vector3d b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    public static Vector3d Cross(Vector3d a, Vector3d b) =>
        new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    public static double Distance(Vector3d a, Vector3d b) => (a - b).Length;

    public static Vector3d Min(Vector3d a, Vector3d b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));

    public static Vector3d Max(Vector3d a, Vector3d b) =>
        new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));

    public static Vector3d Lerp(Vector3d a, Vector3d b, double t) =>
        new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

    public static Vector3d Normalize(Vector3d v)
    {
        var len = v.Length;
        if (len <= 0 || !IsFiniteScalar(len))
            throw new ArgumentOutOfRangeException(nameof(v), "Vector cannot be normalized.");
        return new(v.X / len, v.Y / len, v.Z / len);
    }

    public static bool TryNormalize(Vector3d v, out Vector3d normalized)
    {
        var lenSq = v.LengthSquared;
        if (lenSq < 1e-24 || !IsFiniteScalar(lenSq))
        {
            normalized = default;
            return false;
        }
        var inv = 1.0 / Math.Sqrt(lenSq);
        normalized = new(v.X * inv, v.Y * inv, v.Z * inv);
        return true;
    }

    public static Vector3d operator +(Vector3d a, Vector3d b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vector3d operator -(Vector3d a, Vector3d b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vector3d operator -(Vector3d v) => new(-v.X, -v.Y, -v.Z);
    public static Vector3d operator *(Vector3d v, double s) => new(v.X * s, v.Y * s, v.Z * s);
    public static Vector3d operator *(double s, Vector3d v) => new(v.X * s, v.Y * s, v.Z * s);
    public static Vector3d operator /(Vector3d v, double s) => new(v.X / s, v.Y / s, v.Z / s);
    public static bool operator ==(Vector3d a, Vector3d b) => a.Equals(b);
    public static bool operator !=(Vector3d a, Vector3d b) => !a.Equals(b);

    public bool Equals(Vector3d other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
    public override bool Equals(object? obj) => obj is Vector3d other && Equals(other);
    public override int GetHashCode()
    {
        unchecked
        {
            var h = X.GetHashCode();
            h = (h * 397) ^ Y.GetHashCode();
            h = (h * 397) ^ Z.GetHashCode();
            return h;
        }
    }
    public override string ToString() => $"({X:G}, {Y:G}, {Z:G})";

    internal static bool IsFiniteScalar(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
}

/// <summary>Double-precision unit quaternion for high-precision joint and scene orientation.</summary>
public readonly struct Quaterniond(double x, double y, double z, double w) : IEquatable<Quaterniond>
{
    public double X { get; } = x;
    public double Y { get; } = y;
    public double Z { get; } = z;
    public double W { get; } = w;

    public static Quaterniond Identity => new(0, 0, 0, 1);

    public bool IsFinite => Vector3d.IsFiniteScalar(X) && Vector3d.IsFiniteScalar(Y) && Vector3d.IsFiniteScalar(Z) && Vector3d.IsFiniteScalar(W);
    public double LengthSquared => X * X + Y * Y + Z * Z + W * W;
    public double Length => Math.Sqrt(LengthSquared);

    public Quaternion ToQuaternion() => new((float)X, (float)Y, (float)Z, (float)W);
    public static Quaterniond FromQuaternion(Quaternion q) => new(q.X, q.Y, q.Z, q.W);

    public static Quaterniond Normalize(Quaterniond q)
    {
        var len = q.Length;
        if (len < 1e-15 || !Vector3d.IsFiniteScalar(len))
            throw new ArgumentOutOfRangeException(nameof(q), "Quaternion cannot be normalized.");
        var inv = 1.0 / len;
        return new(q.X * inv, q.Y * inv, q.Z * inv, q.W * inv);
    }

    public static Quaterniond Conjugate(Quaterniond q) => new(-q.X, -q.Y, -q.Z, q.W);

    public static Quaterniond CreateFromAxisAngle(Vector3d axis, double angleRadians)
    {
        if (!Vector3d.IsFiniteScalar(angleRadians))
            throw new ArgumentOutOfRangeException(nameof(angleRadians));
        var n = Vector3d.Normalize(axis);
        var half = angleRadians * 0.5;
        var s = Math.Sin(half);
        var c = Math.Cos(half);
        return new(n.X * s, n.Y * s, n.Z * s, c);
    }

    public static Quaterniond CreateFromYawPitchRoll(double yaw, double pitch, double roll)
    {
        if (!Vector3d.IsFiniteScalar(yaw) || !Vector3d.IsFiniteScalar(pitch) || !Vector3d.IsFiniteScalar(roll))
            throw new ArgumentOutOfRangeException(nameof(yaw));
        double sr = Math.Sin(roll * 0.5), cr = Math.Cos(roll * 0.5);
        double sp = Math.Sin(pitch * 0.5), cp = Math.Cos(pitch * 0.5);
        double sy = Math.Sin(yaw * 0.5), cy = Math.Cos(yaw * 0.5);
        return new(
            cy * sp * cr + sy * cp * sr,
            sy * cp * cr - cy * sp * sr,
            cy * cp * sr - sy * sp * cr,
            cy * cp * cr + sy * sp * sr);
    }

    public static Quaterniond Slerp(Quaterniond a, Quaterniond b, double t)
    {
        var qa = Normalize(a);
        var qb = Normalize(b);
        var dot = qa.X * qb.X + qa.Y * qb.Y + qa.Z * qb.Z + qa.W * qb.W;
        if (dot < 0)
        {
            dot = -dot;
            qb = new(-qb.X, -qb.Y, -qb.Z, -qb.W);
        }
        if (dot > 0.999999)
        {
            return Normalize(new(
                qa.X + (qb.X - qa.X) * t,
                qa.Y + (qb.Y - qa.Y) * t,
                qa.Z + (qb.Z - qa.Z) * t,
                qa.W + (qb.W - qa.W) * t));
        }
        var theta = Math.Acos(Math.Max(-1.0, Math.Min(1.0, dot)));
        var invSin = 1.0 / Math.Sin(theta);
        var wa = Math.Sin((1.0 - t) * theta) * invSin;
        var wb = Math.Sin(t * theta) * invSin;
        return new(
            qa.X * wa + qb.X * wb,
            qa.Y * wa + qb.Y * wb,
            qa.Z * wa + qb.Z * wb,
            qa.W * wa + qb.W * wb);
    }

    public static Quaterniond operator *(Quaterniond a, Quaterniond b) =>
        new(
            a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
            a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

    public Vector3d Transform(Vector3d v)
    {
        var qv = new Vector3d(X, Y, Z);
        var t = 2.0 * Vector3d.Cross(qv, v);
        return v + W * t + Vector3d.Cross(qv, t);
    }

    public static bool operator ==(Quaterniond a, Quaterniond b) => a.Equals(b);
    public static bool operator !=(Quaterniond a, Quaterniond b) => !a.Equals(b);
    public bool Equals(Quaterniond other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z) && W.Equals(other.W);
    public override bool Equals(object? obj) => obj is Quaterniond other && Equals(other);
    public override int GetHashCode()
    {
        unchecked
        {
            var h = X.GetHashCode();
            h = (h * 397) ^ Y.GetHashCode();
            h = (h * 397) ^ Z.GetHashCode();
            h = (h * 397) ^ W.GetHashCode();
            return h;
        }
    }
}

/// <summary>Row-major / row-vector 4x4 double matrix matching System.Numerics.Matrix4x4 conventions.
/// Translation lives in (M41, M42, M43). Supports Camera-Relative conversion to float32.</summary>
public readonly struct Matrix4x4d : IEquatable<Matrix4x4d>
{
    public readonly double M11, M12, M13, M14;
    public readonly double M21, M22, M23, M24;
    public readonly double M31, M32, M33, M34;
    public readonly double M41, M42, M43, M44;

    public Matrix4x4d(
        double m11, double m12, double m13, double m14,
        double m21, double m22, double m23, double m24,
        double m31, double m32, double m33, double m34,
        double m41, double m42, double m43, double m44)
    {
        M11 = m11; M12 = m12; M13 = m13; M14 = m14;
        M21 = m21; M22 = m22; M23 = m23; M24 = m24;
        M31 = m31; M32 = m32; M33 = m33; M34 = m34;
        M41 = m41; M42 = m42; M43 = m43; M44 = m44;
    }

    public static Matrix4x4d Identity => new(
        1, 0, 0, 0,
        0, 1, 0, 0,
        0, 0, 1, 0,
        0, 0, 0, 1);

    public Vector3d Translation => new(M41, M42, M43);

    public bool IsFinite =>
        Vector3d.IsFiniteScalar(M11) && Vector3d.IsFiniteScalar(M12) && Vector3d.IsFiniteScalar(M13) && Vector3d.IsFiniteScalar(M14) &&
        Vector3d.IsFiniteScalar(M21) && Vector3d.IsFiniteScalar(M22) && Vector3d.IsFiniteScalar(M23) && Vector3d.IsFiniteScalar(M24) &&
        Vector3d.IsFiniteScalar(M31) && Vector3d.IsFiniteScalar(M32) && Vector3d.IsFiniteScalar(M33) && Vector3d.IsFiniteScalar(M34) &&
        Vector3d.IsFiniteScalar(M41) && Vector3d.IsFiniteScalar(M42) && Vector3d.IsFiniteScalar(M43) && Vector3d.IsFiniteScalar(M44);

    public bool IsAffine => IsFinite && M14 == 0 && M24 == 0 && M34 == 0 && M44 == 1;

    public static Matrix4x4d CreateTranslation(Vector3d position) => new(
        1, 0, 0, 0,
        0, 1, 0, 0,
        0, 0, 1, 0,
        position.X, position.Y, position.Z, 1);

    public static Matrix4x4d CreateScale(Vector3d scale) => new(
        scale.X, 0, 0, 0,
        0, scale.Y, 0, 0,
        0, 0, scale.Z, 0,
        0, 0, 0, 1);

    public static Matrix4x4d CreateFromQuaternion(Quaterniond q)
    {
        var n = Quaterniond.Normalize(q);
        double xx = n.X * n.X, yy = n.Y * n.Y, zz = n.Z * n.Z;
        double xy = n.X * n.Y, wz = n.Z * n.W, xz = n.Z * n.X;
        double wy = n.Y * n.W, yz = n.Y * n.Z, wx = n.X * n.W;
        return new(
            1 - 2 * (yy + zz), 2 * (xy + wz), 2 * (xz - wy), 0,
            2 * (xy - wz), 1 - 2 * (zz + xx), 2 * (yz + wx), 0,
            2 * (xz + wy), 2 * (yz - wx), 1 - 2 * (yy + xx), 0,
            0, 0, 0, 1);
    }

    /// <summary>Creates S * R * T in row-vector convention (scale, then rotate, then translate).</summary>
    public static Matrix4x4d CreateTrs(Vector3d position, Quaterniond rotation, Vector3d scale)
    {
        var r = CreateFromQuaternion(rotation);
        return new(
            r.M11 * scale.X, r.M12 * scale.X, r.M13 * scale.X, 0,
            r.M21 * scale.Y, r.M22 * scale.Y, r.M23 * scale.Y, 0,
            r.M31 * scale.Z, r.M32 * scale.Z, r.M33 * scale.Z, 0,
            position.X, position.Y, position.Z, 1);
    }

    public static Matrix4x4d FromMatrix4x4(Matrix4x4 m) => new(
        m.M11, m.M12, m.M13, m.M14,
        m.M21, m.M22, m.M23, m.M24,
        m.M31, m.M32, m.M33, m.M34,
        m.M41, m.M42, m.M43, m.M44);

    public Matrix4x4 ToMatrix4x4() => new(
        (float)M11, (float)M12, (float)M13, (float)M14,
        (float)M21, (float)M22, (float)M23, (float)M24,
        (float)M31, (float)M32, (float)M33, (float)M34,
        (float)M41, (float)M42, (float)M43, (float)M44);

    /// <summary>Subtracts cameraWorldPosition in double precision before narrowing to float32,
    /// preventing jitter when rendering millimeter parts inside kilometer-scale sites.</summary>
    public Matrix4x4 ToCameraRelativeMatrix4x4(Vector3d cameraWorldPosition) => new(
        (float)M11, (float)M12, (float)M13, (float)M14,
        (float)M21, (float)M22, (float)M23, (float)M24,
        (float)M31, (float)M32, (float)M33, (float)M34,
        (float)(M41 - cameraWorldPosition.X), (float)(M42 - cameraWorldPosition.Y), (float)(M43 - cameraWorldPosition.Z), (float)M44);

    public Vector3d TransformPoint(Vector3d p) => new(
        p.X * M11 + p.Y * M21 + p.Z * M31 + M41,
        p.X * M12 + p.Y * M22 + p.Z * M32 + M42,
        p.X * M13 + p.Y * M23 + p.Z * M33 + M43);

    public Vector3d TransformNormal(Vector3d n) => new(
        n.X * M11 + n.Y * M21 + n.Z * M31,
        n.X * M12 + n.Y * M22 + n.Z * M32,
        n.X * M13 + n.Y * M23 + n.Z * M33);

    public static Matrix4x4d Transpose(Matrix4x4d m) => new(
        m.M11, m.M21, m.M31, m.M41,
        m.M12, m.M22, m.M32, m.M42,
        m.M13, m.M23, m.M33, m.M43,
        m.M14, m.M24, m.M34, m.M44);

    public static Matrix4x4d operator *(Matrix4x4d a, Matrix4x4d b) => new(
        a.M11 * b.M11 + a.M12 * b.M21 + a.M13 * b.M31 + a.M14 * b.M41,
        a.M11 * b.M12 + a.M12 * b.M22 + a.M13 * b.M32 + a.M14 * b.M42,
        a.M11 * b.M13 + a.M12 * b.M23 + a.M13 * b.M33 + a.M14 * b.M43,
        a.M11 * b.M14 + a.M12 * b.M24 + a.M13 * b.M34 + a.M14 * b.M44,

        a.M21 * b.M11 + a.M22 * b.M21 + a.M23 * b.M31 + a.M24 * b.M41,
        a.M21 * b.M12 + a.M22 * b.M22 + a.M23 * b.M32 + a.M24 * b.M42,
        a.M21 * b.M13 + a.M22 * b.M23 + a.M23 * b.M33 + a.M24 * b.M43,
        a.M21 * b.M14 + a.M22 * b.M24 + a.M23 * b.M34 + a.M24 * b.M44,

        a.M31 * b.M11 + a.M32 * b.M21 + a.M33 * b.M31 + a.M34 * b.M41,
        a.M31 * b.M12 + a.M32 * b.M22 + a.M33 * b.M32 + a.M34 * b.M42,
        a.M31 * b.M13 + a.M32 * b.M23 + a.M33 * b.M33 + a.M34 * b.M43,
        a.M31 * b.M14 + a.M32 * b.M24 + a.M33 * b.M34 + a.M34 * b.M44,

        a.M41 * b.M11 + a.M42 * b.M21 + a.M43 * b.M31 + a.M44 * b.M41,
        a.M41 * b.M12 + a.M42 * b.M22 + a.M43 * b.M32 + a.M44 * b.M42,
        a.M41 * b.M13 + a.M42 * b.M23 + a.M43 * b.M33 + a.M44 * b.M43,
        a.M41 * b.M14 + a.M42 * b.M24 + a.M43 * b.M34 + a.M44 * b.M44);

    public static bool TryInvert(Matrix4x4d m, out Matrix4x4d result)
    {
        // Fast exact affine inversion when last column is (0, 0, 0, 1).
        if (m.M14 == 0 && m.M24 == 0 && m.M34 == 0 && m.M44 == 1)
        {
            var c11 = m.M22 * m.M33 - m.M23 * m.M32;
            var c12 = -(m.M21 * m.M33 - m.M23 * m.M31);
            var c13 = m.M21 * m.M32 - m.M22 * m.M31;
            var det = m.M11 * c11 + m.M12 * c12 + m.M13 * c13;
            if (Math.Abs(det) < 1e-24 || !Vector3d.IsFiniteScalar(det))
            {
                result = default;
                return false;
            }
            var inv = 1.0 / det;
            var r11 = c11 * inv;
            var r12 = -(m.M12 * m.M33 - m.M13 * m.M32) * inv;
            var r13 = (m.M12 * m.M23 - m.M13 * m.M22) * inv;

            var r21 = c12 * inv;
            var r22 = (m.M11 * m.M33 - m.M13 * m.M31) * inv;
            var r23 = -(m.M11 * m.M23 - m.M13 * m.M21) * inv;

            var r31 = c13 * inv;
            var r32 = -(m.M11 * m.M32 - m.M12 * m.M31) * inv;
            var r33 = (m.M11 * m.M22 - m.M12 * m.M21) * inv;

            var tx = -(m.M41 * r11 + m.M42 * r21 + m.M43 * r31);
            var ty = -(m.M41 * r12 + m.M42 * r22 + m.M43 * r32);
            var tz = -(m.M41 * r13 + m.M42 * r23 + m.M43 * r33);
            result = new(
                r11, r12, r13, 0,
                r21, r22, r23, 0,
                r31, r32, r33, 0,
                tx, ty, tz, 1);
            return result.IsFinite;
        }

        // General 4x4 cofactors.
        double a = m.M11, b = m.M12, c = m.M13, d = m.M14;
        double e = m.M21, f = m.M22, g = m.M23, h = m.M24;
        double i = m.M31, j = m.M32, k = m.M33, l = m.M34;
        double mm = m.M41, n = m.M42, o = m.M43, p = m.M44;

        double kp_lo = k * p - l * o;
        double jp_ln = j * p - l * n;
        double jo_kn = j * o - k * n;
        double ip_lm = i * p - l * mm;
        double io_km = i * o - k * mm;
        double in_jm = i * n - j * mm;

        double a11 = +(f * kp_lo - g * jp_ln + h * jo_kn);
        double a12 = -(e * kp_lo - g * ip_lm + h * io_km);
        double a13 = +(e * jp_ln - f * ip_lm + h * in_jm);
        double a14 = -(e * jo_kn - f * io_km + g * in_jm);

        double det4 = a * a11 + b * a12 + c * a13 + d * a14;
        if (Math.Abs(det4) < 1e-24 || !Vector3d.IsFiniteScalar(det4))
        {
            result = default;
            return false;
        }

        double invDet = 1.0 / det4;
        double gp_ho = g * p - h * o;
        double fp_hn = f * p - h * n;
        double fo_gn = f * o - g * n;
        double ep_hm = e * p - h * mm;
        double eo_gm = e * o - g * mm;
        double en_fm = e * n - f * mm;
        double gl_hk = g * l - h * k;
        double fl_hj = f * l - h * j;
        double fk_gj = f * k - g * j;
        double el_hi = e * l - h * i;
        double ek_gi = e * k - g * i;
        double ej_fi = e * j - f * i;

        result = new(
            a11 * invDet, -(b * kp_lo - c * jp_ln + d * jo_kn) * invDet, +(b * gp_ho - c * fp_hn + d * fo_gn) * invDet, -(b * gl_hk - c * fl_hj + d * fk_gj) * invDet,
            a12 * invDet, +(a * kp_lo - c * ip_lm + d * io_km) * invDet, -(a * gp_ho - c * ep_hm + d * eo_gm) * invDet, +(a * gl_hk - c * el_hi + d * ek_gi) * invDet,
            a13 * invDet, -(a * jp_ln - b * ip_lm + d * in_jm) * invDet, +(a * fp_hn - b * ep_hm + d * en_fm) * invDet, -(a * fl_hj - b * el_hi + d * ej_fi) * invDet,
            a14 * invDet, +(a * jo_kn - b * io_km + c * in_jm) * invDet, -(a * fo_gn - b * eo_gm + c * en_fm) * invDet, +(a * fk_gj - b * ek_gi + c * ej_fi) * invDet);
        return result.IsFinite;
    }

    public static bool operator ==(Matrix4x4d a, Matrix4x4d b) => a.Equals(b);
    public static bool operator !=(Matrix4x4d a, Matrix4x4d b) => !a.Equals(b);
    public bool Equals(Matrix4x4d o) =>
        M11 == o.M11 && M12 == o.M12 && M13 == o.M13 && M14 == o.M14 &&
        M21 == o.M21 && M22 == o.M22 && M23 == o.M23 && M24 == o.M24 &&
        M31 == o.M31 && M32 == o.M32 && M33 == o.M33 && M34 == o.M34 &&
        M41 == o.M41 && M42 == o.M42 && M43 == o.M43 && M44 == o.M44;
    public override bool Equals(object? obj) => obj is Matrix4x4d other && Equals(other);
    public override int GetHashCode()
    {
        unchecked
        {
            var h = M11.GetHashCode();
            h = (h * 397) ^ M22.GetHashCode();
            h = (h * 397) ^ M33.GetHashCode();
            h = (h * 397) ^ M41.GetHashCode();
            h = (h * 397) ^ M42.GetHashCode();
            h = (h * 397) ^ M43.GetHashCode();
            return h;
        }
    }
}

/// <summary>Double-precision axis-aligned bounding box.</summary>
public readonly struct Bounds3Dd : IEquatable<Bounds3Dd>
{
    public Vector3d Minimum { get; }
    public Vector3d Maximum { get; }
    public Vector3d Center => (Minimum + Maximum) * 0.5;
    public Vector3d Size => Maximum - Minimum;
    public double Radius => Size.Length * 0.5;

    public Bounds3Dd(Vector3d minimum, Vector3d maximum)
    {
        if (!minimum.IsFinite || !maximum.IsFinite || minimum.X > maximum.X || minimum.Y > maximum.Y || minimum.Z > maximum.Z)
            throw new ArgumentOutOfRangeException(nameof(minimum));
        Minimum = minimum;
        Maximum = maximum;
    }

    public static Bounds3Dd FromBounds3D(Bounds3D b) => new(Vector3d.FromVector3(b.Minimum), Vector3d.FromVector3(b.Maximum));

    public Bounds3D ToBounds3D()
    {
        var min = Minimum.ToVector3();
        var max = Maximum.ToVector3();
        // Guard float rounding so min <= max always holds.
        return new(Vector3.Min(min, max), Vector3.Max(min, max));
    }

    public Bounds3Dd Union(Bounds3Dd other) => new(Vector3d.Min(Minimum, other.Minimum), Vector3d.Max(Maximum, other.Maximum));

    public Bounds3Dd Union(Vector3d point)
    {
        if (!point.IsFinite) throw new ArgumentOutOfRangeException(nameof(point));
        return new(Vector3d.Min(Minimum, point), Vector3d.Max(Maximum, point));
    }

    public bool Contains(Vector3d point) =>
        point.X >= Minimum.X && point.X <= Maximum.X &&
        point.Y >= Minimum.Y && point.Y <= Maximum.Y &&
        point.Z >= Minimum.Z && point.Z <= Maximum.Z;

    public bool Intersects(Bounds3Dd other) =>
        Minimum.X <= other.Maximum.X && Maximum.X >= other.Minimum.X &&
        Minimum.Y <= other.Maximum.Y && Maximum.Y >= other.Minimum.Y &&
        Minimum.Z <= other.Maximum.Z && Maximum.Z >= other.Minimum.Z;

    /// <summary>Exact AABB transformation using Arvo's center-extent method (no 8-corner allocation).</summary>
    public Bounds3Dd Transform(Matrix4x4d matrix)
    {
        if (!matrix.IsFinite) throw new ArgumentOutOfRangeException(nameof(matrix));
        var center = matrix.TransformPoint(Center);
        var half = Size * 0.5;
        var ex = Math.Abs(matrix.M11) * half.X + Math.Abs(matrix.M21) * half.Y + Math.Abs(matrix.M31) * half.Z;
        var ey = Math.Abs(matrix.M12) * half.X + Math.Abs(matrix.M22) * half.Y + Math.Abs(matrix.M32) * half.Z;
        var ez = Math.Abs(matrix.M13) * half.X + Math.Abs(matrix.M23) * half.Y + Math.Abs(matrix.M33) * half.Z;
        var ext = new Vector3d(ex, ey, ez);
        return new(center - ext, center + ext);
    }

    public bool IntersectsRay(Vector3d origin, Vector3d direction, double maxDistance, out double hitDistance)
    {
        hitDistance = 0;
        double near = 0, far = maxDistance;
        if (!Slab(origin.X, direction.X, Minimum.X, Maximum.X, ref near, ref far) ||
            !Slab(origin.Y, direction.Y, Minimum.Y, Maximum.Y, ref near, ref far) ||
            !Slab(origin.Z, direction.Z, Minimum.Z, Maximum.Z, ref near, ref far))
            return false;
        hitDistance = near;
        return true;

        static bool Slab(double o, double d, double lo, double hi, ref double t0, ref double t1)
        {
            if (Math.Abs(d) < 1e-15) return o >= lo && o <= hi;
            var a = (lo - o) / d;
            var b = (hi - o) / d;
            if (a > b) (a, b) = (b, a);
            t0 = Math.Max(t0, a);
            t1 = Math.Min(t1, b);
            return t0 <= t1;
        }
    }

    public bool Equals(Bounds3Dd other) => Minimum.Equals(other.Minimum) && Maximum.Equals(other.Maximum);
    public override bool Equals(object? obj) => obj is Bounds3Dd other && Equals(other);
    public override int GetHashCode() => unchecked((Minimum.GetHashCode() * 397) ^ Maximum.GetHashCode());
}

/// <summary>Six-plane view frustum extracted from a row-vector 0..1 depth view-projection matrix.</summary>
public readonly struct Frustum3D
{
    // Use plain scalar floats rather than System.Numerics.Vector4 SIMD intrinsics:
    // Mono Wasm 10.0 interpreter tier-up (at 6,000 entries) can miscompile multi-Vector4
    // struct construction/copies inside FromViewProjection, corrupting the left plane's Z/W.
    private readonly struct Plane4(float x, float y, float z, float w)
    {
        public readonly float X = x;
        public readonly float Y = y;
        public readonly float Z = z;
        public readonly float W = w;
    }

    private readonly Plane4 _left, _right, _bottom, _top, _near, _far;

    private Frustum3D(Plane4 left, Plane4 right, Plane4 bottom, Plane4 top, Plane4 near, Plane4 far)
    {
        _left = NormalizePlane(left);
        _right = NormalizePlane(right);
        _bottom = NormalizePlane(bottom);
        _top = NormalizePlane(top);
        _near = NormalizePlane(near);
        _far = NormalizePlane(far);
    }

    /// <summary>Extracts planes from row-vector viewProjection (clip space: -w&lt;=x,y&lt;=w, 0&lt;=z&lt;=w).</summary>
    public static Frustum3D FromViewProjection(Matrix4x4 vp)
    {
        // Row-vector p * vp => clip.x = dot(p, col1), clip.y = dot(p, col2), clip.z = dot(p, col3), clip.w = dot(p, col4).
        var left = new Plane4(vp.M14 + vp.M11, vp.M24 + vp.M21, vp.M34 + vp.M31, vp.M44 + vp.M41);
        var right = new Plane4(vp.M14 - vp.M11, vp.M24 - vp.M21, vp.M34 - vp.M31, vp.M44 - vp.M41);
        var bottom = new Plane4(vp.M14 + vp.M12, vp.M24 + vp.M22, vp.M34 + vp.M32, vp.M44 + vp.M42);
        var top = new Plane4(vp.M14 - vp.M12, vp.M24 - vp.M22, vp.M34 - vp.M32, vp.M44 - vp.M42);
        // Valid for both standard (0..1) and reversed-Z (1..0) because both satisfy 0 <= z <= w.
        var near = new Plane4(vp.M13, vp.M23, vp.M33, vp.M43);
        var far = new Plane4(vp.M14 - vp.M13, vp.M24 - vp.M23, vp.M34 - vp.M33, vp.M44 - vp.M43);
        return new(left, right, bottom, top, near, far);
    }

    public bool Intersects(Bounds3Dd bounds) => IntersectsCameraRelative(bounds, Vector3d.Zero);

    public bool IntersectsCameraRelative(Bounds3Dd worldBounds, Vector3d cameraWorldPosition)
    {
        var minX = (float)(worldBounds.Minimum.X - cameraWorldPosition.X);
        var minY = (float)(worldBounds.Minimum.Y - cameraWorldPosition.Y);
        var minZ = (float)(worldBounds.Minimum.Z - cameraWorldPosition.Z);
        var maxX = (float)(worldBounds.Maximum.X - cameraWorldPosition.X);
        var maxY = (float)(worldBounds.Maximum.Y - cameraWorldPosition.Y);
        var maxZ = (float)(worldBounds.Maximum.Z - cameraWorldPosition.Z);
        return !Outside(_left, minX, minY, minZ, maxX, maxY, maxZ) &&
               !Outside(_right, minX, minY, minZ, maxX, maxY, maxZ) &&
               !Outside(_bottom, minX, minY, minZ, maxX, maxY, maxZ) &&
               !Outside(_top, minX, minY, minZ, maxX, maxY, maxZ) &&
               !Outside(_near, minX, minY, minZ, maxX, maxY, maxZ) &&
               !Outside(_far, minX, minY, minZ, maxX, maxY, maxZ);
    }

    private static bool Outside(in Plane4 plane, float minX, float minY, float minZ, float maxX, float maxY, float maxZ)
    {
        var px = plane.X >= 0 ? maxX : minX;
        var py = plane.Y >= 0 ? maxY : minY;
        var pz = plane.Z >= 0 ? maxZ : minZ;
        return plane.X * px + plane.Y * py + plane.Z * pz + plane.W < 0;
    }

    private static Plane4 NormalizePlane(in Plane4 p)
    {
        var len = Math.Sqrt((double)p.X * p.X + (double)p.Y * p.Y + (double)p.Z * p.Z);
        if (len < 1e-12 || double.IsNaN(len) || double.IsInfinity(len))
            return new(0, 0, 0, 1);
        var inv = (float)(1.0 / len);
        return new(p.X * inv, p.Y * inv, p.Z * inv, p.W * inv);
    }
}
