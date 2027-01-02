using System.Numerics;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering;
/// <summary>Optional same-queue triangle targets. Graphics only: no camera, scene graph or engine dependency.
/// Render commands precede texture reads on the same ordered queue; no implicit cross-device copies.</summary>
public interface IGpuTriangleSurfaceFeature : IRenderSurfaceGpuFeature, ICompositionSurfaceInteropFeature
{
    string TriangleBackend { get; }

    void RenderTriangles(GpuSurfaceWriteFrame target, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent);
}

/// <summary>Immutable RGBA8 straight-alpha, top-left texture. Copies caller memory; GPU caches own uploads.</summary>
public sealed class GpuTextureData
{
    private static long _nextId;
    public long ResourceId { get; } = System.Threading.Interlocked.Increment(ref _nextId);
    public int Width { get; }
    public int Height { get; }
    public ReadOnlyMemory<byte> Pixels { get; }

    public GpuTextureData(int width, int height, ReadOnlySpan<byte> pixels)
    {
        if (width <= 0 || height <= 0 || width > 4096 || height > 4096 || pixels.Length != checked(width * height * 4))
            throw new ArgumentOutOfRangeException(nameof(width));
        Width = width;
        Height = height;
        Pixels = pixels.ToArray();
    }
}

public enum GpuMeshAlphaMode { Opaque, Blend }

/// <summary>Immutable indexed triangles. ABI: position3, normal3, color4, uv2; 48 bytes per vertex.
/// Basic opaque/cutout or premultiplied blend material with vertex Lambert lighting. No PBR.</summary>
public sealed class GpuTriangleBatch
{
    private static long _nextGeometryId;
    public const int VertexFloats = 12;
    /// <summary>Identity of copied immutable geometry; preserved by pose/material updates.</summary>
    public long GeometryId { get; }
    public ReadOnlyMemory<float> Vertices { get; }
    public ReadOnlyMemory<uint> Indices { get; }
    public GpuTextureData? Texture { get; }
    public Matrix4x4 World { get; }
    public Matrix4x4 NormalTransform { get; }
    public Vector4 Tint { get; }
    public Vector4 Light { get; }
    public float Ambient { get; }
    public float AlphaCutoff { get; }
    public GpuMeshAlphaMode AlphaMode { get; }
    public Vector3 GeometryCenter { get; }

    public GpuTriangleBatch(ReadOnlySpan<float> vertices, ReadOnlySpan<uint> indices, Matrix4x4 world, Vector4 tint, GpuTextureData? texture = null, Vector3? lightDirection = null, float lightIntensity = 1, float ambient = 1, float alphaCutoff = 0, GpuMeshAlphaMode alphaMode = GpuMeshAlphaMode.Opaque)
    {
        if (vertices.Length == 0 || vertices.Length % VertexFloats != 0 || vertices.Length > 12 * 250000 || indices.Length == 0 || indices.Length % 3 != 0 || indices.Length > 1500000)
            throw new ArgumentOutOfRangeException(nameof(vertices));
        foreach (var v in vertices)
            if (!Finite(v))
                throw new ArgumentOutOfRangeException(nameof(vertices));
        foreach (var i in indices)
            if (i >= vertices.Length / VertexFloats)
                throw new ArgumentOutOfRangeException(nameof(indices));
        ValidateWorld(world);
        if (!Finite(tint.X) || !Finite(tint.Y) || !Finite(tint.Z) || tint.X < 0 || tint.Y < 0 || tint.Z < 0 || tint.X > 1 || tint.Y > 1 || tint.Z > 1 || !Finite(tint.W) || tint.W < 0 || tint.W > 1 || alphaMode == GpuMeshAlphaMode.Opaque && tint.W != 1 || !Enum.IsDefined(typeof(GpuMeshAlphaMode), alphaMode) || !Finite(ambient) || ambient < 0 || ambient > 1 || !Finite(lightIntensity) || lightIntensity < 0 || lightIntensity > 16 || !Finite(alphaCutoff) || alphaCutoff < 0 || alphaCutoff > 1)
            throw new ArgumentOutOfRangeException(nameof(tint));
        var light = lightDirection ?? Vector3.UnitZ;
        if (!Finite(light.X) || !Finite(light.Y) || !Finite(light.Z) || !Finite(light.LengthSquared()) || light.LengthSquared() < 1e-12f)
            throw new ArgumentOutOfRangeException(nameof(lightDirection));
        Matrix4x4.Invert(world, out var inverse);
        if (!Finite(inverse))
            throw new ArgumentOutOfRangeException(nameof(world));
        NormalTransform = Matrix4x4.Transpose(inverse);
        GeometryId = System.Threading.Interlocked.Increment(ref _nextGeometryId);
        var minimum = new Vector3(float.PositiveInfinity); var maximum = new Vector3(float.NegativeInfinity);
        for (var i = 0; i < vertices.Length; i += VertexFloats)
        { var position = new Vector3(vertices[i], vertices[i + 1], vertices[i + 2]); minimum = Vector3.Min(minimum, position); maximum = Vector3.Max(maximum, position); }
        GeometryCenter = minimum * .5f + maximum * .5f;
        AlphaMode = alphaMode;
        Vertices = vertices.ToArray();
        Indices = indices.ToArray();
        World = world;
        Tint = tint;
        Texture = texture;
        Light = new(Vector3.Normalize(light), lightIntensity);
        Ambient = ambient;
        AlphaCutoff = alphaCutoff;
    }

    /// <summary>Reuse immutable geometry/material memory for animation; validate only the pose.</summary>
    public GpuTriangleBatch WithWorld(Matrix4x4 world) => new(this, world, Texture);
    public GpuTriangleBatch WithTexture(GpuTextureData? texture) => new(this, World, texture);
    /// <summary>Reuse immutable geometry identity while overriding pose/tint/alpha for overlays or highlights.</summary>
    public GpuTriangleBatch WithTint(Matrix4x4 world, Vector4 tint, GpuMeshAlphaMode alphaMode, bool clearTexture = false)
    {
        if (!Finite(tint.X) || !Finite(tint.Y) || !Finite(tint.Z) || tint.X < 0 || tint.Y < 0 || tint.Z < 0 || tint.X > 1 || tint.Y > 1 || tint.Z > 1 ||
            !Finite(tint.W) || tint.W < 0 || tint.W > 1 || (alphaMode == GpuMeshAlphaMode.Opaque && tint.W != 1) || !Enum.IsDefined(typeof(GpuMeshAlphaMode), alphaMode))
            throw new ArgumentOutOfRangeException(nameof(tint));
        return new(this, world, clearTexture ? null : Texture, tint, alphaMode, AlphaCutoff);
    }
    internal GpuTriangleBatch WithMaterial(Matrix4x4 world, Vector4 tint, GpuTextureData? texture, GpuMeshAlphaMode alphaMode, float alphaCutoff)
    {
        if (!Finite(tint.X) || !Finite(tint.Y) || !Finite(tint.Z) || tint.X < 0 || tint.Y < 0 || tint.Z < 0 || tint.X > 1 || tint.Y > 1 || tint.Z > 1 ||
            !Finite(tint.W) || tint.W < 0 || tint.W > 1 || (alphaMode == GpuMeshAlphaMode.Opaque && tint.W != 1) ||
            !Enum.IsDefined(typeof(GpuMeshAlphaMode), alphaMode) || !Finite(alphaCutoff) || alphaCutoff < 0 || alphaCutoff > 1)
            throw new ArgumentOutOfRangeException(nameof(tint));
        return new(this, world, texture, tint, alphaMode, alphaCutoff);
    }
    /// <summary>Dynamic updates replace immutable geometry and receive a fresh cache identity.</summary>
    public GpuTriangleBatch WithGeometry(ReadOnlySpan<float> vertices, ReadOnlySpan<uint> indices) =>
        new(vertices, indices, World, Tint, Texture, new Vector3(Light.X, Light.Y, Light.Z), Light.W, Ambient, AlphaCutoff, AlphaMode);
    private GpuTriangleBatch(GpuTriangleBatch source, Matrix4x4 world, GpuTextureData? texture)
        : this(source, world, texture, source.Tint, source.AlphaMode, source.AlphaCutoff) { }
    private GpuTriangleBatch(GpuTriangleBatch source, Matrix4x4 world, GpuTextureData? texture, Vector4 tint, GpuMeshAlphaMode alphaMode, float alphaCutoff)
    {
        ValidateWorld(world);
        Matrix4x4.Invert(world, out var inverse);
        var normal = Matrix4x4.Transpose(inverse);
        if (!Finite(normal))
            throw new ArgumentOutOfRangeException(nameof(world));
        World = world;
        NormalTransform = normal;
        GeometryId = source.GeometryId;
        GeometryCenter = source.GeometryCenter; AlphaMode = alphaMode;
        Vertices = source.Vertices;
        Indices = source.Indices;
        Texture = texture;
        Tint = tint;
        Light = source.Light;
        Ambient = source.Ambient;
        AlphaCutoff = alphaMode == GpuMeshAlphaMode.Blend ? 0f : alphaCutoff;
    }

    public GpuTriangleUniforms Uniforms(Matrix4x4 viewProjection)
    {
        var transform = World * viewProjection;
        if (!Finite(viewProjection) || !Finite(transform))
            throw new ArgumentOutOfRangeException(nameof(viewProjection));
        return new(transform, NormalTransform, Tint, Light, new(Ambient, AlphaCutoff, AlphaMode == GpuMeshAlphaMode.Blend ? 1 : 0, 0));
    }

    /// <summary>Opaque/cutout first, then blended instances back to front by projected
    /// bounds center. Stable ties. This is model sorting, not order-independent transparency:
    /// intersecting meshes and overlapping triangles within a mesh need a separate strategy.</summary>
    public static IReadOnlyList<GpuTriangleBatch> OrderForRendering(IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 projection)
    {
        ValidateScene(batches); ValidateViewProjection(projection);
        if (!batches.Any(b => b.AlphaMode == GpuMeshAlphaMode.Blend)) return batches;
        var opaque = batches.Where(b => b.AlphaMode == GpuMeshAlphaMode.Opaque);
        var blended = batches.Where(b => b.AlphaMode == GpuMeshAlphaMode.Blend).OrderByDescending(b =>
        {
            var point = Vector4.Transform(Vector4Factory.Create(b.GeometryCenter, 1f), b.World * projection);
            return point.W > 0 ? point.Z / point.W : float.PositiveInfinity;
        });
        return opaque.Concat(blended).ToArray();
    }

    public static void ValidateViewProjection(Matrix4x4 matrix)
    { if (!Finite(matrix)) throw new ArgumentOutOfRangeException(nameof(matrix)); }

    public static void ValidateScene(IReadOnlyList<GpuTriangleBatch> batches) =>
        ValidateScene(batches, 1024, 32L * 1024 * 1024);

    public static void ValidateScene(IReadOnlyList<GpuTriangleBatch> batches, int maximumBatches, long maximumStagingBytes)
    {
        if (maximumBatches < 1 || maximumStagingBytes < 1024)
            throw new ArgumentOutOfRangeException(nameof(maximumBatches));
        if (batches is null || batches.Count > maximumBatches)
            throw new ArgumentOutOfRangeException(nameof(batches));
        long bytes = 0;
        foreach (var b in batches)
        {
            if (b is null)
                throw new ArgumentException("Null mesh batch.", nameof(batches));
            bytes = checked(bytes + (long)b.Vertices.Length * 4 + (long)b.Indices.Length * 4 + (b.Texture?.Pixels.Length ?? 0));
            if (bytes > maximumStagingBytes)
                throw new InvalidOperationException($"Mesh submission staging budget exceeded ({maximumStagingBytes / (1024 * 1024)} MiB).");
        }
    }

    public static void ValidateWorld(Matrix4x4 world)
    {
        float[] values = [world.M11, world.M12, world.M13, world.M14, world.M21, world.M22, world.M23, world.M24, world.M31, world.M32, world.M33, world.M34, world.M41, world.M42, world.M43, world.M44];
        if (values.Any(v => !Finite(v)) || world.M14 != 0 || world.M24 != 0 || world.M34 != 0 || world.M44 != 1 || !Matrix4x4.Invert(world, out _))
            throw new ArgumentOutOfRangeException(nameof(world));
    }

    private static bool Finite(Matrix4x4 m) => Finite(m.M11) && Finite(m.M12) && Finite(m.M13) && Finite(m.M14) && Finite(m.M21) && Finite(m.M22) && Finite(m.M23) && Finite(m.M24) && Finite(m.M31) && Finite(m.M32) && Finite(m.M33) && Finite(m.M34) && Finite(m.M41) && Finite(m.M42) && Finite(m.M43) && Finite(m.M44);
    private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
}

[StructLayout(LayoutKind.Sequential)]
public readonly struct GpuTriangleUniforms(Matrix4x4 transform, Matrix4x4 normal, Vector4 tint, Vector4 light, Vector4 parameters)
{
    public readonly Matrix4x4 Transform = transform, Normal = normal;
    public readonly Vector4 Tint = tint, Light = light, Parameters = parameters;
}
