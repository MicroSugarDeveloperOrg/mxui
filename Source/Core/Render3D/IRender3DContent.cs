using System.Numerics;
namespace MicroSugar.Mxui.Rendering.ThreeD;
/// <summary>Engine-owned content marker. Engine object trees do not enter the shared UI contract.</summary>
public interface IRender3DContent { }
/// <summary>Immutable first renderer content. A depth-tested cube, not a full scene engine.</summary>
public sealed class Cube3DContent : IRender3DContent
{
    public Matrix4x4 World { get; }
    internal IReadOnlyList<GpuTriangleBatch> Batches { get; }
    public Cube3DContent(Matrix4x4? world = null)
    {
        World = world ?? Matrix4x4.Identity;
        // Invertibility also rejects most invalid transforms; inspect all elements for NaN/Infinity.
        var values = new[]{World.M11,World.M12,World.M13,World.M14,World.M21,World.M22,World.M23,World.M24,
            World.M31,World.M32,World.M33,World.M34,World.M41,World.M42,World.M43,World.M44};
        if (values.Any(v => float.IsNaN(v) || float.IsInfinity(v)) || World.M14 != 0 || World.M24 != 0 || World.M34 != 0 || World.M44 != 1 || !Matrix4x4.Invert(World, out _))
            throw new ArgumentOutOfRangeException(nameof(world));
        Batches = Render3DContent.Cube(World);
    }
    public bool TryPick(Ray3D ray, out Vector3 worldPoint)
    {
        worldPoint = default;
        if (!Finite(ray.Origin.X) || !Finite(ray.Origin.Y) || !Finite(ray.Origin.Z) ||
            !Finite(ray.Direction.X) || !Finite(ray.Direction.Y) || !Finite(ray.Direction.Z) || ray.Direction.LengthSquared() < 1e-16f) return false;
        Matrix4x4.Invert(World, out var inverse);
        var origin = Vector3.Transform(ray.Origin, inverse); var direction = Vector3.TransformNormal(ray.Direction, inverse);
        float enter = 0, exit = float.PositiveInfinity;
        if (!Slab(origin.X, direction.X, ref enter, ref exit) || !Slab(origin.Y, direction.Y, ref enter, ref exit) ||
            !Slab(origin.Z, direction.Z, ref enter, ref exit)) { worldPoint = default; return false; }
        worldPoint = Vector3.Transform(origin + direction * (enter > 0 ? enter : exit), World); return true;
    }
    private static bool Slab(float origin, float direction, ref float enter, ref float exit)
    {
        if (Math.Abs(direction) < 1e-8f) return origin >= -.5f && origin <= .5f;
        var a = (-.5f - origin) / direction; var b = (.5f - origin) / direction; if (a > b) { var t = a; a = b; b = t; }
        enter = Math.Max(enter, a); exit = Math.Min(exit, b); return enter <= exit;
    }
    private static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
}
