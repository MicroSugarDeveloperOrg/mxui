using System.Globalization;
using System.Numerics;

namespace MicroSugar.Mxui.Rendering.ThreeD;

/// <summary>Smooth spherical-arc camera transition between two <see cref="Camera3D"/> poses (cubic ease-out).</summary>
public sealed class CameraTween3D
{
    private readonly Camera3D _from;
    private readonly Camera3D _to;
    private readonly double _durationSeconds;
    private double _elapsedSeconds;

    public CameraTween3D(Camera3D from, Camera3D to, double durationSeconds = 0.28)
    {
        _from = from ?? throw new ArgumentNullException(nameof(from));
        _to = to ?? throw new ArgumentNullException(nameof(to));
        if (double.IsNaN(durationSeconds) || double.IsInfinity(durationSeconds) || durationSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(durationSeconds));
        _durationSeconds = durationSeconds;
        Current = from;
    }

    public Camera3D TargetCamera => _to;
    public Camera3D Current { get; private set; }
    public double Progress => Math.Max(0.0, Math.Min(1.0, _elapsedSeconds / _durationSeconds));
    public bool IsComplete => _elapsedSeconds >= _durationSeconds;

    public Camera3D Advance(TimeSpan delta)
    {
        if (delta.TotalSeconds > 0)
            _elapsedSeconds = Math.Min(_durationSeconds, _elapsedSeconds + delta.TotalSeconds);
        Current = Evaluate(Progress);
        return Current;
    }

    public Camera3D Evaluate(double normalizedT)
    {
        var t = Math.Max(0.0, Math.Min(1.0, normalizedT));
        if (t <= 0.0) return _from;
        if (t >= 1.0) return _to;

        // Cubic ease-out for crisp engineering CAD feel
        var inv = 1.0 - t;
        var eased = 1.0 - inv * inv * inv;

        var target = Vector3d.Lerp(_from.WorldTarget, _to.WorldTarget, eased);
        var fromOff = _from.WorldPosition - _from.WorldTarget;
        var toOff = _to.WorldPosition - _to.WorldTarget;
        var fromDist = Math.Max(1e-5, fromOff.Length);
        var toDist = Math.Max(1e-5, toOff.Length);
        var dist = fromDist + (toDist - fromDist) * eased;

        var dir = SlerpDirection(fromOff / fromDist, toOff / toDist, eased, Vector3d.FromVector3(_to.Up));
        var pos = target + dir * dist;

        var up = Vector3.Normalize(Vector3.Lerp(_from.Up, _to.Up, (float)eased));
        if (up.LengthSquared() < 1e-6f || Vector3d.Cross(target - pos, Vector3d.FromVector3(up)).LengthSquared < 1e-8)
            up = _to.Up;

        var fov = (float)(_from.FieldOfView + (_to.FieldOfView - _from.FieldOfView) * eased);
        var near = (float)(_from.NearPlane + (_to.NearPlane - _from.NearPlane) * eased);
        var far = (float)(_from.FarPlane + (_to.FarPlane - _from.FarPlane) * eased);
        var orthoH = (float)(_from.OrthographicHeight + (_to.OrthographicHeight - _from.OrthographicHeight) * eased);
        return new Camera3D(pos, target, up, fov, near, far, _to.Projection, orthoH);
    }

    private static Vector3d SlerpDirection(Vector3d a, Vector3d b, double t, Vector3d fallbackUp)
    {
        var dot = Math.Max(-1.0, Math.Min(1.0, Vector3d.Dot(a, b)));
        if (dot > 0.9999)
            return Vector3d.Normalize(Vector3d.Lerp(a, b, t));
        if (dot < -0.9999)
        {
            var ortho = Vector3d.Cross(a, Math.Abs(Vector3d.Dot(a, fallbackUp)) < 0.9 ? fallbackUp : Vector3d.UnitX);
            var q = Quaterniond.CreateFromAxisAngle(Vector3d.Normalize(ortho), Math.PI * t);
            return Vector3d.Normalize(q.Transform(a));
        }
        var theta = Math.Acos(dot);
        var sinTheta = Math.Sin(theta);
        var w0 = Math.Sin((1.0 - t) * theta) / sinTheta;
        var w1 = Math.Sin(t * theta) / sinTheta;
        return Vector3d.Normalize(a * w0 + b * w1);
    }
}
