using System.Numerics;
namespace MicroSugar.Mxui.Rendering.ThreeD;

/// <summary>Right-handed camera; normalized device depth is 0..1 (with optional Reversed-Z 1..0).
/// Supports double-precision world coordinates for Camera-Relative rendering. All angles are radians.</summary>
public enum CameraProjection { Perspective, Orthographic }
public sealed class Camera3D
{
    public CameraProjection Projection { get; }
    public float OrthographicHeight { get; }
    public Vector3 Position { get; }
    public Vector3 Target { get; }
    public Vector3d WorldPosition { get; }
    public Vector3d WorldTarget { get; }
    public Vector3 Up { get; }
    public float FieldOfView { get; }
    public float NearPlane { get; }
    public float FarPlane { get; }
    public static Camera3D Default { get; } = new(new(3, 2, 4), Vector3.Zero, Vector3.UnitY);
    public Camera3D(Vector3 position, Vector3 target, Vector3 up, float fieldOfView = MathFConstants.Pi / 3, float nearPlane = .1f, float farPlane = 100, CameraProjection projection = CameraProjection.Perspective, float orthographicHeight = 2)
        : this(Vector3d.FromVector3(position), Vector3d.FromVector3(target), up, fieldOfView, nearPlane, farPlane, projection, orthographicHeight, validateFloatRange: true)
    {
    }

    public Camera3D(Vector3d worldPosition, Vector3d worldTarget, Vector3 up, float fieldOfView = MathFConstants.Pi / 3, float nearPlane = .1f, float farPlane = 100, CameraProjection projection = CameraProjection.Perspective, float orthographicHeight = 2)
        : this(worldPosition, worldTarget, up, fieldOfView, nearPlane, farPlane, projection, orthographicHeight, validateFloatRange: false)
    {
    }

    private Camera3D(Vector3d worldPosition, Vector3d worldTarget, Vector3 up, float fieldOfView, float nearPlane, float farPlane, CameraProjection projection, float orthographicHeight, bool validateFloatRange)
    {
        if (!worldPosition.IsFinite || !worldTarget.IsFinite || !Finite(up) || !Finite(fieldOfView) || !Finite(nearPlane) || !Finite(farPlane) ||
            up.LengthSquared() > 1e12f || farPlane > 1e9f ||
            nearPlane <= 0 || farPlane <= nearPlane || fieldOfView <= 0 || fieldOfView >= MathFConstants.Pi)
            throw new ArgumentOutOfRangeException(nameof(worldPosition));
        if (validateFloatRange && (worldPosition.LengthSquared > 1e12 || worldTarget.LengthSquared > 1e12))
            throw new ArgumentOutOfRangeException(nameof(worldPosition));
        if (worldPosition.LengthSquared > 1e24 || worldTarget.LengthSquared > 1e24)
            throw new ArgumentOutOfRangeException(nameof(worldPosition));
        var forward = worldTarget - worldPosition;
        if (forward.LengthSquared < 1e-10 || Vector3d.Cross(forward, Vector3d.FromVector3(up)).LengthSquared < 1e-10)
            throw new ArgumentOutOfRangeException(nameof(worldPosition));
        if (!Enum.IsDefined(typeof(CameraProjection),projection)||!Finite(orthographicHeight)||orthographicHeight<=0||orthographicHeight>1e6f)throw new ArgumentOutOfRangeException(nameof(projection));
        Projection=projection;OrthographicHeight=orthographicHeight;
        WorldPosition = worldPosition; WorldTarget = worldTarget;
        Position = worldPosition.ToVector3(); Target = worldTarget.ToVector3(); Up = Vector3.Normalize(up); FieldOfView = fieldOfView; NearPlane = nearPlane; FarPlane = farPlane;
    }
    private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    private static bool Finite(Vector3 v) => Finite(v.X) && Finite(v.Y) && Finite(v.Z);
    public Matrix4x4 ViewProjection(float aspect) => ViewProjection(aspect, reversedZ: false);
    public Matrix4x4 ViewProjection(float aspect, bool reversedZ)
    {
        ValidateAspect(aspect);
        return Matrix4x4.CreateLookAt(Position, Target, Up) * CreateProjectionMatrix(aspect, reversedZ);
    }
    /// <summary>Computes ViewProjection with the camera placed at the origin so large world coordinates
    /// can be subtracted in double precision per object without float32 jitter.</summary>
    public Matrix4x4 CameraRelativeViewProjection(float aspect, bool reversedZ = false)
    {
        ValidateAspect(aspect);
        var relTarget = (WorldTarget - WorldPosition).ToVector3();
        return Matrix4x4.CreateLookAt(Vector3.Zero, relTarget, Up) * CreateProjectionMatrix(aspect, reversedZ);
    }
    private void ValidateAspect(float aspect)
    {
        if (!Finite(aspect) || aspect <= 0) throw new ArgumentOutOfRangeException(nameof(aspect));
        if (Projection == CameraProjection.Orthographic && !Finite(OrthographicHeight * aspect)) throw new ArgumentOutOfRangeException(nameof(aspect));
    }
    private Matrix4x4 CreateProjectionMatrix(float aspect, bool reversedZ)
    {
        if (!reversedZ)
            return Projection == CameraProjection.Orthographic
                ? Matrix4x4.CreateOrthographic(OrthographicHeight * aspect, OrthographicHeight, NearPlane, FarPlane)
                : Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, aspect, NearPlane, FarPlane);

        // Reversed-Z maps near plane to 1 and far plane to 0 in right-handed 0..1 clip depth.
        if (Projection == CameraProjection.Orthographic)
        {
            var width = OrthographicHeight * aspect;
            var invRange = 1f / (FarPlane - NearPlane);
            return new(
                2f / width, 0, 0, 0,
                0, 2f / OrthographicHeight, 0, 0,
                0, 0, invRange, 0,
                0, 0, FarPlane * invRange, 1);
        }
        var yScale = (float)(1.0 / Math.Tan(FieldOfView * 0.5));
        var xScale = yScale / aspect;
        var invDist = 1f / (FarPlane - NearPlane);
        return new(
            xScale, 0, 0, 0,
            0, yScale, 0, 0,
            0, 0, NearPlane * invDist, -1,
            0, 0, NearPlane * FarPlane * invDist, 0);
    }
    public Ray3D GetRay(Point local, Size viewport)
    {
        if (viewport.Width <= 0 || viewport.Height <= 0 || double.IsNaN(viewport.Width) || double.IsInfinity(viewport.Width) ||
            double.IsNaN(viewport.Height) || double.IsInfinity(viewport.Height) || double.IsNaN(local.X) || double.IsInfinity(local.X) ||
            double.IsNaN(local.Y) || double.IsInfinity(local.Y)) throw new ArgumentOutOfRangeException(nameof(viewport));
        if (!Matrix4x4.Invert(ViewProjection((float)(viewport.Width / viewport.Height)), out var inverse))
            throw new InvalidOperationException("Camera projection is singular.");
        var x = (float)(local.X / viewport.Width * 2 - 1); var y = (float)(1 - local.Y / viewport.Height * 2);
        var near = Vector4.Transform(new Vector4(x, y, 0, 1), inverse); var far = Vector4.Transform(new Vector4(x, y, 1, 1), inverse);
        var a = new Vector3(near.X, near.Y, near.Z) / near.W; var b = new Vector3(far.X, far.Y, far.Z) / far.W;
        return new Ray3D(a, Vector3.Normalize(b - a));
    }
    /// <summary>Creates a double-precision world ray using camera-relative inverse projection to avoid large-coordinate precision loss.</summary>
    public Ray3Dd GetWorldRay(Point local, Size viewport)
    {
        if (viewport.Width <= 0 || viewport.Height <= 0 || double.IsNaN(viewport.Width) || double.IsInfinity(viewport.Width) ||
            double.IsNaN(viewport.Height) || double.IsInfinity(viewport.Height) || double.IsNaN(local.X) || double.IsInfinity(local.X) ||
            double.IsNaN(local.Y) || double.IsInfinity(local.Y)) throw new ArgumentOutOfRangeException(nameof(viewport));
        if (!Matrix4x4.Invert(CameraRelativeViewProjection((float)(viewport.Width / viewport.Height)), out var inverse))
            throw new InvalidOperationException("Camera projection is singular.");
        var x = (float)(local.X / viewport.Width * 2 - 1); var y = (float)(1 - local.Y / viewport.Height * 2);
        var near = Vector4.Transform(new Vector4(x, y, 0, 1), inverse); var far = Vector4.Transform(new Vector4(x, y, 1, 1), inverse);
        var a = new Vector3d(near.X / near.W, near.Y / near.W, near.Z / near.W);
        var b = new Vector3d(far.X / far.W, far.Y / far.W, far.Z / far.W);
        return new Ray3Dd(WorldPosition + a, Vector3d.Normalize(b - a));
    }
    /// <summary>Projects a double-precision world point to logical 2D viewport coordinates and normalized depth [0..1].
    /// Returns false if the point lies behind the camera or outside the clip depth range.</summary>
    public bool TryProjectToScreen(Vector3d worldPoint, Size viewport, out Point screenPoint, out double normalizedDepth)
    {
        screenPoint = default;
        normalizedDepth = 0;
        if (!worldPoint.IsFinite || viewport.Width <= 0 || viewport.Height <= 0 || double.IsNaN(viewport.Width) || double.IsInfinity(viewport.Width) || double.IsNaN(viewport.Height) || double.IsInfinity(viewport.Height))
            return false;
        var rel = (worldPoint - WorldPosition).ToVector3();
        var vp = CameraRelativeViewProjection((float)(viewport.Width / viewport.Height));
        var clip = Vector4.Transform(Vector4Factory.Create(rel, 1f), vp);
        if (clip.W <= 1e-6f || float.IsNaN(clip.W) || float.IsInfinity(clip.W))
            return false;
        var ndcX = (double)clip.X / clip.W;
        var ndcY = (double)clip.Y / clip.W;
        var ndcZ = (double)clip.Z / clip.W;
        if (ndcZ < 0 || ndcZ > 1)
            return false;
        screenPoint = new Point((ndcX + 1.0) * 0.5 * viewport.Width, (1.0 - ndcY) * 0.5 * viewport.Height);
        normalizedDepth = ndcZ;
        return true;
    }
    private static class MathFConstants { public const float Pi = 3.14159265358979323846f; }
}
public readonly struct Ray3D(Vector3 origin, Vector3 direction)
{ public Vector3 Origin { get; } = origin; public Vector3 Direction { get; } = direction; }
public readonly struct Ray3Dd(Vector3d origin, Vector3d direction)
{
    public Vector3d Origin { get; } = origin;
    public Vector3d Direction { get; } = direction;
    public Ray3D ToRay3D() => new(Origin.ToVector3(), Direction.ToVector3());
    public static Ray3Dd FromRay3D(Ray3D ray) => new(Vector3d.FromVector3(ray.Origin), Vector3d.FromVector3(ray.Direction));
}