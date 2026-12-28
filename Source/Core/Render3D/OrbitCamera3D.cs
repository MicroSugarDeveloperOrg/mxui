using System.Numerics;

namespace MicroSugar.Mxui.Rendering.ThreeD;

/// <summary>Standard engineering orthographic/perspective viewpoints.</summary>
public enum StandardView3D
{
    Front,
    Back,
    Left,
    Right,
    Top,
    Bottom,
    Isometric,
    IsometricBack
}

/// <summary>Explicit UI-thread double-precision camera authoring; no timer, native input subscription or engine.
/// Pan accepts DIP deltas and viewport height. Zoom factor &gt; 1 moves closer.</summary>
public sealed class OrbitCamera3D
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private Vector3d _target;
    private Vector3d _up, _right, _forward;
    private double _yaw, _pitch, _distance;
    private float _height;
    private CameraProjection _projection;
    private float _fov, _near, _far;

    public OrbitCamera3D(Camera3D? camera = null)
    {
        ApplyCamera(camera ?? Camera3D.Default);
    }

    private void ApplyCamera(Camera3D c)
    {
        _target = c.WorldTarget;
        var delta = c.WorldPosition - c.WorldTarget;
        _up = Vector3d.Normalize(Vector3d.FromVector3(c.Up));
        var fallbackAxis = Math.Abs(Vector3d.Dot(_up, Vector3d.UnitZ)) < 0.9 ? Vector3d.UnitZ : Vector3d.UnitX;
        _right = Vector3d.Normalize(Vector3d.Cross(_up, fallbackAxis));
        _forward = Vector3d.Cross(_right, _up);
        _distance = delta.Length;
        _yaw = Math.Atan2(Vector3d.Dot(delta, _right), Vector3d.Dot(delta, _forward));
        _pitch = Math.Asin(Math.Max(-1.0, Math.Min(1.0, Vector3d.Dot(delta, _up) / _distance)));
        _projection = c.Projection;
        _height = c.OrthographicHeight;
        _fov = c.FieldOfView;
        _near = c.NearPlane;
        _far = c.FarPlane;
    }

    private void Check()
    {
        if (_thread != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Author the camera on its UI thread.");
    }

    private static void Finite(double v, string name)
    {
        if (double.IsNaN(v) || double.IsInfinity(v))
            throw new ArgumentOutOfRangeException(name);
    }

    public Vector3d Target
    {
        get { Check(); return _target; }
        set
        {
            Check();
            if (!value.IsFinite || value.LengthSquared > 1e24) throw new ArgumentOutOfRangeException(nameof(value));
            _target = value;
        }
    }

    public double Distance { get { Check(); return _distance; } }
    public double Yaw { get { Check(); return _yaw; } }
    public double Pitch { get { Check(); return _pitch; } }

    public Camera3D Camera
    {
        get
        {
            Check();
            var cp = Math.Cos(_pitch);
            var offset = (_right * (Math.Sin(_yaw) * cp) + _up * Math.Sin(_pitch) + _forward * (Math.Cos(_yaw) * cp)) * _distance;
            return new(_target + offset, _target, _up.ToVector3(), _fov, _near, _far, _projection, _height);
        }
    }

    public void Reset(Camera3D? camera = null)
    {
        Check();
        ApplyCamera(camera ?? Camera3D.Default);
    }

    public void SetProjection(CameraProjection projection)
    {
        Check();
        if (!Enum.IsDefined(typeof(CameraProjection), projection))
            throw new ArgumentOutOfRangeException(nameof(projection));
        if (_projection != projection)
        {
            // Preserve apparent scale at the target plane when toggling projection modes.
            if (projection == CameraProjection.Orthographic)
                _height = (float)Math.Max(0.0001, Math.Min(1e6, 2.0 * _distance * Math.Tan(_fov * 0.5)));
            else
                _distance = Math.Max(_near * 2.0, Math.Min(_far * 0.95, _height / (2.0 * Math.Tan(_fov * 0.5))));
        }
        _projection = projection;
    }

    public void Orbit(float yawRadians, float pitchRadians)
    {
        Check();
        Finite(yawRadians, nameof(yawRadians));
        Finite(pitchRadians, nameof(pitchRadians));
        _yaw = Math.IEEERemainder(_yaw + yawRadians, Math.PI * 2.0);
        _pitch = Math.Max(-1.55, Math.Min(1.55, _pitch + pitchRadians));
    }

    /// <summary>Orbits both camera position and target around an arbitrary picked 3D world pivot point.</summary>
    public void OrbitAround(Vector3d pivot, float yawRadians, float pitchRadians)
    {
        Check();
        if (!pivot.IsFinite || pivot.LengthSquared > 1e24) throw new ArgumentOutOfRangeException(nameof(pivot));
        Finite(yawRadians, nameof(yawRadians));
        Finite(pitchRadians, nameof(pitchRadians));

        var oldYaw = _yaw;
        var oldPitch = _pitch;
        Orbit(yawRadians, pitchRadians);
        var dYaw = _yaw - oldYaw;
        var dPitch = _pitch - oldPitch;

        var c = Camera;
        var viewDir = Vector3d.Normalize(c.WorldTarget - c.WorldPosition);
        var camRight = Vector3d.Normalize(Vector3d.Cross(viewDir, _up));
        var qYaw = Quaterniond.CreateFromAxisAngle(_up, dYaw);
        var qPitch = Quaterniond.CreateFromAxisAngle(camRight, -dPitch);
        var rot = qYaw * qPitch;

        var relTarget = _target - pivot;
        var rotatedTarget = pivot + rot.Transform(relTarget);
        if (!rotatedTarget.IsFinite || rotatedTarget.LengthSquared > 1e24)
            throw new ArgumentOutOfRangeException(nameof(pivot));
        _target = rotatedTarget;
    }

    public void Pan(float deltaX, float deltaY, float viewportHeight)
    {
        Check();
        Finite(deltaX, nameof(deltaX));
        Finite(deltaY, nameof(deltaY));
        Finite(viewportHeight, nameof(viewportHeight));
        if (viewportHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(viewportHeight));
        var c = Camera;
        var forward = Vector3d.Normalize(c.WorldTarget - c.WorldPosition);
        var right = Vector3d.Normalize(Vector3d.Cross(forward, _up));
        var up = Vector3d.Cross(right, forward);
        var extent = _projection == CameraProjection.Orthographic ? _height : 2.0 * _distance * Math.Tan(_fov * 0.5);
        var target = _target + (-right * deltaX + up * deltaY) * (extent / viewportHeight);
        if (!target.IsFinite || target.LengthSquared > 1e24)
            throw new ArgumentOutOfRangeException(nameof(deltaX));
        _target = target;
    }

    public void Zoom(float factor)
    {
        Check();
        Finite(factor, nameof(factor));
        if (factor <= 0)
            throw new ArgumentOutOfRangeException(nameof(factor));
        if (_projection == CameraProjection.Orthographic)
            _height = (float)Math.Max(0.0001, Math.Min(1e6, _height / factor));
        else
            _distance = Math.Max(_near * 2.0, Math.Min(_far * 0.95, _distance / factor));
    }

    /// <summary>Zooms while smoothly shifting the focus target toward a hovered/picked 3D world point.</summary>
    public void ZoomToward(Vector3d focusPoint, float factor)
    {
        Check();
        if (!focusPoint.IsFinite || focusPoint.LengthSquared > 1e24) throw new ArgumentOutOfRangeException(nameof(focusPoint));
        Finite(factor, nameof(factor));
        if (factor <= 0) throw new ArgumentOutOfRangeException(nameof(factor));
        var oldDistance = _distance;
        Zoom(factor);
        if (factor > 1f)
        {
            var pull = Math.Max(0.0, Math.Min(0.5, 1.0 - 1.0 / factor));
            _target = Vector3d.Lerp(_target, focusPoint, pull);
        }
        else if (oldDistance > 0 && _distance > oldDistance)
        {
            // Keep target stable while zooming out.
        }
    }

    /// <summary>Snaps orientation to a standard engineering view, optionally fitting target bounds.</summary>
    public void SetStandardView(StandardView3D view, Bounds3Dd? fitBounds = null, float aspect = 1f, float margin = 1.15f)
    {
        Check();
        if (!Enum.IsDefined(typeof(StandardView3D), view))
            throw new ArgumentOutOfRangeException(nameof(view));

        // Note: _right = Cross(+Y, +Z) = +X, _forward = Cross(+X, +Y) = +Z.
        // Offset direction = right*sin(yaw)*cos(pitch) + up*sin(pitch) + forward*cos(yaw)*cos(pitch).
        const double isoPitch = 0.6154797086703873; // atan(1 / sqrt(2)) ~= 35.264 deg
        switch (view)
        {
            case StandardView3D.Front: _yaw = 0; _pitch = 0; break;
            case StandardView3D.Back: _yaw = Math.PI; _pitch = 0; break;
            case StandardView3D.Right: _yaw = Math.PI * 0.5; _pitch = 0; break;
            case StandardView3D.Left: _yaw = -Math.PI * 0.5; _pitch = 0; break;
            case StandardView3D.Top: _yaw = 0; _pitch = 1.55; break;
            case StandardView3D.Bottom: _yaw = 0; _pitch = -1.55; break;
            case StandardView3D.Isometric: _yaw = Math.PI * 0.25; _pitch = isoPitch; break;
            case StandardView3D.IsometricBack: _yaw = -Math.PI * 0.75; _pitch = isoPitch; break;
        }

        if (fitBounds is { } bounds)
            Fit(bounds, aspect, margin);
    }

    /// <summary>Orients the camera along an arbitrary world direction pointing from target toward the eye (used by 26-zone ViewCube).</summary>
    public void SetDirection(Vector3d directionFromTarget, Bounds3Dd? fitBounds = null, float aspect = 1f, float margin = 1.15f)
    {
        Check();
        if (!directionFromTarget.IsFinite || directionFromTarget.LengthSquared < 1e-12)
            throw new ArgumentOutOfRangeException(nameof(directionFromTarget));

        var dir = Vector3d.Normalize(directionFromTarget);
        var upDot = Math.Max(-1.0, Math.Min(1.0, Vector3d.Dot(dir, _up)));
        _pitch = Math.Max(-1.55, Math.Min(1.55, Math.Asin(upDot)));
        var horizRight = Vector3d.Dot(dir, _right);
        var horizForward = Vector3d.Dot(dir, _forward);
        if (horizRight * horizRight + horizForward * horizForward > 1e-9)
            _yaw = Math.Atan2(horizRight, horizForward);

        if (fitBounds is { } bounds)
            Fit(bounds, aspect, margin);
    }

    public void Fit(Bounds3D bounds, float aspect, float margin = 1.15f) =>
        Fit(Bounds3Dd.FromBounds3D(bounds), aspect, margin);

    public void Fit(Bounds3Dd bounds, float aspect, float margin = 1.15f)
    {
        Check();
        Finite(aspect, nameof(aspect));
        Finite(margin, nameof(margin));
        if (aspect <= 0 || margin < 1 || margin > 10)
            throw new ArgumentOutOfRangeException(nameof(aspect));
        var radius = Math.Max(0.0001, bounds.Size.Length * 0.5);
        var vertical = Math.Sin(_fov * 0.5);
        var horizontal = Math.Sin(Math.Atan(Math.Tan(_fov * 0.5) * aspect));
        var distance = radius / Math.Min(vertical, horizontal) * margin;
        var height = Math.Max(0.0001, radius * 2.0 * Math.Max(1.0, 1.0 / aspect) * margin);
        if (!bounds.Center.IsFinite || bounds.Center.LengthSquared > 1e24 || distance > 1e9 || height > 1e6)
            throw new ArgumentOutOfRangeException(nameof(bounds));
        var near = (float)Math.Max(0.00001, (distance - radius) * 0.25);
        var far = (float)Math.Min(1e9, Math.Max(near + 1.0, distance + radius * 4.0));
        var cp = Math.Cos(_pitch);
        var dir = _right * (Math.Sin(_yaw) * cp) + _up * Math.Sin(_pitch) + _forward * (Math.Cos(_yaw) * cp);
        _ = new Camera3D(bounds.Center + dir * distance, bounds.Center, _up.ToVector3(), _fov, near, far, _projection, (float)height);
        _target = bounds.Center;
        _distance = distance;
        _height = (float)height;
        _near = near;
        _far = far;
    }
}
