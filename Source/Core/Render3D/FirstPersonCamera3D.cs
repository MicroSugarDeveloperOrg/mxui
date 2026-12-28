using System.Numerics;

namespace MicroSugar.Mxui.Rendering.ThreeD;

/// <summary>Explicit UI-thread double-precision first-person walkthrough / free-fly camera.
/// Designed for industrial plant safety inspections and 3D game/scene exploration with optional
/// floor clamping and sliding AABB obstacle collision against a <see cref="Scene3DGraph"/>.</summary>
public sealed class FirstPersonCamera3D
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private Vector3d _position;
    private Vector3d _up, _right, _forward;
    private double _yaw, _pitch;
    private double _moveSpeed;
    private double _collisionRadius;
    private float _fov, _near, _far;

    public FirstPersonCamera3D(Camera3D? camera = null, double moveSpeed = 4.0, double collisionRadius = 0.35)
    {
        if (!Vector3d.IsFiniteScalar(moveSpeed) || moveSpeed <= 0 || moveSpeed > 10000)
            throw new ArgumentOutOfRangeException(nameof(moveSpeed));
        if (!Vector3d.IsFiniteScalar(collisionRadius) || collisionRadius < 0 || collisionRadius > 100)
            throw new ArgumentOutOfRangeException(nameof(collisionRadius));
        _moveSpeed = moveSpeed;
        _collisionRadius = collisionRadius;
        ApplyCamera(camera ?? Camera3D.Default);
    }

    private void Check()
    {
        if (_thread != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Author the first-person camera on its UI thread.");
    }

    private static void Finite(double value, string name)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new ArgumentOutOfRangeException(name);
    }

    private void ApplyCamera(Camera3D c)
    {
        _position = c.WorldPosition;
        _up = Vector3d.Normalize(Vector3d.FromVector3(c.Up));
        var fallbackAxis = Math.Abs(Vector3d.Dot(_up, Vector3d.UnitZ)) < 0.9 ? Vector3d.UnitZ : Vector3d.UnitX;
        _right = Vector3d.Normalize(Vector3d.Cross(_up, fallbackAxis));
        _forward = Vector3d.Cross(_right, _up);

        var look = c.WorldTarget - c.WorldPosition;
        var dir = look.LengthSquared > 1e-12 ? Vector3d.Normalize(look) : -_forward;
        _pitch = Math.Max(-1.50, Math.Min(1.50, Math.Asin(Math.Max(-1.0, Math.Min(1.0, Vector3d.Dot(dir, _up))))));
        _yaw = Math.Atan2(Vector3d.Dot(dir, _right), Vector3d.Dot(dir, _forward));
        _fov = c.FieldOfView;
        _near = c.NearPlane;
        _far = c.FarPlane;
    }

    public Vector3d Position
    {
        get { Check(); return _position; }
        set
        {
            Check();
            if (!value.IsFinite || value.LengthSquared > 1e24) throw new ArgumentOutOfRangeException(nameof(value));
            _position = value;
        }
    }

    public double Yaw { get { Check(); return _yaw; } }
    public double Pitch { get { Check(); return _pitch; } }

    public double MoveSpeed
    {
        get { Check(); return _moveSpeed; }
        set
        {
            Check();
            Finite(value, nameof(value));
            if (value <= 0 || value > 10000) throw new ArgumentOutOfRangeException(nameof(value));
            _moveSpeed = value;
        }
    }

    public double CollisionRadius
    {
        get { Check(); return _collisionRadius; }
        set
        {
            Check();
            Finite(value, nameof(value));
            if (value < 0 || value > 100) throw new ArgumentOutOfRangeException(nameof(value));
            _collisionRadius = value;
        }
    }

    /// <summary>Normalized 3D look direction including pitch.</summary>
    public Vector3d LookDirection
    {
        get
        {
            Check();
            var cp = Math.Cos(_pitch);
            return Vector3d.Normalize(_right * (Math.Sin(_yaw) * cp) + _up * Math.Sin(_pitch) + _forward * (Math.Cos(_yaw) * cp));
        }
    }

    /// <summary>Normalized horizontal forward direction projected onto the ground plane.</summary>
    public Vector3d FlatForward
    {
        get
        {
            Check();
            return Vector3d.Normalize(_right * Math.Sin(_yaw) + _forward * Math.Cos(_yaw));
        }
    }

    /// <summary>Normalized horizontal right direction perpendicular to look and world up.</summary>
    public Vector3d FlatRight
    {
        get
        {
            Check();
            return Vector3d.Normalize(Vector3d.Cross(FlatForward, _up));
        }
    }

    public Camera3D Camera
    {
        get
        {
            Check();
            var dir = LookDirection;
            return new Camera3D(_position, _position + dir * 2.0, _up.ToVector3(), _fov, _near, _far, CameraProjection.Perspective);
        }
    }

    public void Reset(Camera3D? camera = null)
    {
        Check();
        ApplyCamera(camera ?? Camera3D.Default);
    }

    /// <summary>Rotates viewing direction by yaw (around world up) and clamped pitch radians.</summary>
    public void Look(double deltaYawRadians, double deltaPitchRadians)
    {
        Check();
        Finite(deltaYawRadians, nameof(deltaYawRadians));
        Finite(deltaPitchRadians, nameof(deltaPitchRadians));
        _yaw = Math.IEEERemainder(_yaw + deltaYawRadians, Math.PI * 2.0);
        _pitch = Math.Max(-1.50, Math.Min(1.50, _pitch + deltaPitchRadians));
    }

    /// <summary>Moves freely along look/strafe/up axes without obstacle collision.</summary>
    public void Move(double forwardInput, double rightInput, double upInput, double deltaSeconds, bool planarWalk = false)
    {
        Check();
        var delta = ComputeDisplacement(forwardInput, rightInput, upInput, deltaSeconds, planarWalk);
        var next = _position + delta;
        if (!next.IsFinite || next.LengthSquared > 1e24) throw new ArgumentOutOfRangeException(nameof(forwardInput));
        _position = next;
    }

    /// <summary>Moves with optional floor elevation clamping and per-axis sliding AABB collision
    /// against visible pickable solid nodes in <paramref name="scene"/>.</summary>
    public bool MoveWithCollision(
        double forwardInput,
        double rightInput,
        double upInput,
        double deltaSeconds,
        Scene3DGraph? scene,
        double? floorHeight = null,
        bool planarWalk = false,
        uint obstacleLayerMask = uint.MaxValue)
    {
        Check();
        if (floorHeight is { } fh) Finite(fh, nameof(floorHeight));
        var delta = ComputeDisplacement(forwardInput, rightInput, upInput, deltaSeconds, planarWalk);
        var collided = false;
        var candidate = _position;

        if (scene is not null && _collisionRadius > 1e-6)
        {
            scene.UpdateWorldTransforms();
            var obstacles = CollectObstacles(scene, obstacleLayerMask);

            // Resolve X, Z, Y independently for smooth wall sliding.
            if (Math.Abs(delta.X) > 1e-12)
            {
                var tryX = new Vector3d(candidate.X + delta.X, candidate.Y, candidate.Z);
                if (!IntersectsAny(tryX, _collisionRadius, obstacles)) candidate = tryX;
                else collided = true;
            }
            if (Math.Abs(delta.Z) > 1e-12)
            {
                var tryZ = new Vector3d(candidate.X, candidate.Y, candidate.Z + delta.Z);
                if (!IntersectsAny(tryZ, _collisionRadius, obstacles)) candidate = tryZ;
                else collided = true;
            }
            if (Math.Abs(delta.Y) > 1e-12)
            {
                var tryY = new Vector3d(candidate.X, candidate.Y + delta.Y, candidate.Z);
                if (!IntersectsAny(tryY, _collisionRadius, obstacles)) candidate = tryY;
                else collided = true;
            }
        }
        else
        {
            candidate = _position + delta;
        }

        if (floorHeight is { } minY)
        {
            var upProj = Vector3d.Dot(candidate, _up);
            if (upProj < minY)
            {
                candidate += _up * (minY - upProj);
                collided = true;
            }
        }

        if (!candidate.IsFinite || candidate.LengthSquared > 1e24)
            throw new ArgumentOutOfRangeException(nameof(forwardInput));
        _position = candidate;
        return collided;
    }

    private Vector3d ComputeDisplacement(double forwardInput, double rightInput, double upInput, double deltaSeconds, bool planarWalk)
    {
        Finite(forwardInput, nameof(forwardInput));
        Finite(rightInput, nameof(rightInput));
        Finite(upInput, nameof(upInput));
        Finite(deltaSeconds, nameof(deltaSeconds));
        if (deltaSeconds < 0) throw new ArgumentOutOfRangeException(nameof(deltaSeconds));

        var fwd = planarWalk ? FlatForward : LookDirection;
        var right = FlatRight;
        var move = fwd * forwardInput + right * rightInput + _up * upInput;
        var len = move.Length;
        if (len > 1.0) move /= len;
        return move * (_moveSpeed * deltaSeconds);
    }

    private static List<Bounds3Dd> CollectObstacles(Scene3DGraph scene, uint layerMask)
    {
        var list = new List<Bounds3Dd>();
        var stack = new Stack<Scene3DNode>();
        stack.Push(scene.Root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            node.EnsureVisibility();
            if (!node.IsEffectivelyVisible) continue;
            for (var i = 0; i < node.Children.Count; i++) stack.Push(node.Children[i]);

            if (!node.IsPickable || (node.LayerMask & layerMask) == 0) continue;
            if (node.Mesh is null && node.Geometry is null && node.InstancedMesh is null) continue;
            if (node.TryGetWorldBounds(out var bounds))
                list.Add(bounds);
        }
        return list;
    }

    private static bool IntersectsAny(Vector3d point, double radius, List<Bounds3Dd> obstacles)
    {
        var r2 = radius * radius;
        for (var i = 0; i < obstacles.Count; i++)
        {
            var b = obstacles[i];
            var cx = Math.Max(b.Minimum.X, Math.Min(point.X, b.Maximum.X));
            var cy = Math.Max(b.Minimum.Y, Math.Min(point.Y, b.Maximum.Y));
            var cz = Math.Max(b.Minimum.Z, Math.Min(point.Z, b.Maximum.Z));
            var dx = point.X - cx;
            var dy = point.Y - cy;
            var dz = point.Z - cz;
            if (dx * dx + dy * dy + dz * dz < r2)
                return true;
        }
        return false;
    }
}
