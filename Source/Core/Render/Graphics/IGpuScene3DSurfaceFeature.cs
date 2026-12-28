using System.Numerics;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Supported GPU 3D primitive topologies for multi-primitive industrial rendering.</summary>
public enum GpuPrimitiveTopology
{
    TriangleList = 0,
    LineList = 1,
    LineStrip = 2,
    PointList = 3
}

/// <summary>Face culling mode for 3D triangle passes.</summary>
public enum GpuCullMode
{
    None = 0,
    Back = 1,
    Front = 2
}

/// <summary>Polygon fill mode for CAD shaded/wireframe/overlay passes.</summary>
public enum GpuFillMode
{
    Solid = 0,
    Wireframe = 1
}

/// <summary>Shading model requested by a 3D mesh draw.</summary>
public enum GpuShadingMode
{
    BasicLambert = 0,
    Unlit = 1,
    PbrMetallicRoughness = 2
}

/// <summary>Capability report for backends implementing <see cref="IGpuScene3DSurfaceFeature"/>.</summary>
public readonly struct GpuScene3DCapabilities
{
    public bool SupportsLines { get; }
    public bool SupportsPoints { get; }
    public bool SupportsInstancing { get; }
    public bool SupportsClipPlanes { get; }
    public bool SupportsPbrLighting { get; }
    public bool SupportsWireframe { get; }
    public bool SupportsBinaryPacket { get; }
    public bool SupportsShadows { get; }
    public bool SupportsNormalMaps { get; }
    public int MaxClipPlanes { get; }
    public int MaxLights { get; }

    public GpuScene3DCapabilities(
        bool supportsLines,
        bool supportsPoints,
        bool supportsInstancing,
        bool supportsClipPlanes,
        bool supportsPbrLighting,
        bool supportsWireframe,
        bool supportsBinaryPacket = false,
        int maxClipPlanes = 6,
        int maxLights = 4,
        bool supportsShadows = false,
        bool supportsNormalMaps = false)
    {
        SupportsLines = supportsLines;
        SupportsPoints = supportsPoints;
        SupportsInstancing = supportsInstancing;
        SupportsClipPlanes = supportsClipPlanes;
        SupportsPbrLighting = supportsPbrLighting;
        SupportsWireframe = supportsWireframe;
        SupportsBinaryPacket = supportsBinaryPacket;
        SupportsShadows = supportsShadows;
        SupportsNormalMaps = supportsNormalMaps;
        MaxClipPlanes = maxClipPlanes;
        MaxLights = maxLights;
    }

    public static GpuScene3DCapabilities FullSoftwareCompiled { get; } = new(
        supportsLines: true,
        supportsPoints: true,
        supportsInstancing: true,
        supportsClipPlanes: true,
        supportsPbrLighting: true,
        supportsWireframe: true,
        supportsBinaryPacket: false,
        maxClipPlanes: 6,
        maxLights: 4,
        supportsShadows: true,
        supportsNormalMaps: true);
}

/// <summary>Graphics-only GPU light descriptor (Camera-Relative space). Max 4 active lights per submission.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct GpuLightParameters
{
    /// <summary>xyz = normalized direction toward light (when w == 0) or camera-relative position (w == 1 point, w == 2 spot).</summary>
    public readonly Vector4 PositionOrDirection;
    /// <summary>rgb = linear color, w = intensity.</summary>
    public readonly Vector4 ColorIntensity;
    /// <summary>xyz = normalized spot aim direction, w = range (0 = infinite).</summary>
    public readonly Vector4 SpotDirectionRange;
    /// <summary>x = innerConeCos, y = outerConeCos, z = enabled (1 or 0), w = reserved.</summary>
    public readonly Vector4 ConeAndFlags;

    public GpuLightParameters(Vector4 positionOrDirection, Vector4 colorIntensity, Vector4 spotDirectionRange, Vector4 coneAndFlags)
    {
        PositionOrDirection = positionOrDirection;
        ColorIntensity = colorIntensity;
        SpotDirectionRange = spotDirectionRange;
        ConeAndFlags = coneAndFlags;
    }

    public static GpuLightParameters Directional(Vector3 directionTowardLight, Vector3 color, float intensity = 1f)
    {
        var d = directionTowardLight.LengthSquared() > 1e-12f ? Vector3.Normalize(directionTowardLight) : Vector3.UnitZ;
        return new(new(d, 0f), new(color, intensity), Vector4.Zero, new(1f, 0f, 1f, 0f));
    }
}

/// <summary>Graphics-only engineering and PBR material parameters attached to a mesh draw.</summary>
public readonly struct GpuEngineeringMaterial
{
    public GpuShadingMode ShadingMode { get; }
    public GpuCullMode CullMode { get; }
    public GpuFillMode FillMode { get; }
    public float Metallic { get; }
    public float Roughness { get; }
    public float OcclusionStrength { get; }
    public Vector3 Emissive { get; }
    public float DepthBias { get; }
    public float DepthBiasSlope { get; }
    public bool DepthTest { get; }
    public bool DepthWrite { get; }
    public Vector4? OutlineColor { get; }
    public GpuTextureData? NormalTexture { get; }
    public float NormalScale { get; }

    public static GpuEngineeringMaterial Default { get; } = new(
        GpuShadingMode.BasicLambert, GpuCullMode.None, GpuFillMode.Solid,
        0f, 0.6f, 1f, Vector3.Zero, 0f, 0f, true, true, null);

    public GpuEngineeringMaterial(
        GpuShadingMode shadingMode,
        GpuCullMode cullMode = GpuCullMode.None,
        GpuFillMode fillMode = GpuFillMode.Solid,
        float metallic = 0f,
        float roughness = 0.6f,
        float occlusionStrength = 1f,
        Vector3 emissive = default,
        float depthBias = 0f,
        float depthBiasSlope = 0f,
        bool depthTest = true,
        bool depthWrite = true,
        Vector4? outlineColor = null,
        GpuTextureData? normalTexture = null,
        float normalScale = 1f)
    {
        ShadingMode = shadingMode;
        CullMode = cullMode;
        FillMode = fillMode;
        Metallic = metallic < 0f ? 0f : metallic > 1f ? 1f : metallic;
        Roughness = roughness < 0.04f ? 0.04f : roughness > 1f ? 1f : roughness;
        OcclusionStrength = occlusionStrength < 0f ? 0f : occlusionStrength > 1f ? 1f : occlusionStrength;
        Emissive = emissive;
        DepthBias = depthBias;
        DepthBiasSlope = depthBiasSlope;
        DepthTest = depthTest;
        DepthWrite = depthWrite;
        OutlineColor = outlineColor;
        NormalTexture = normalTexture;
        NormalScale = normalTexture is null || float.IsNaN(normalScale) || float.IsInfinity(normalScale)
            ? 0f
            : (normalScale < 0f ? 0f : normalScale > 10f ? 10f : normalScale);
    }
}

/// <summary>Single triangle mesh draw reusing immutable <see cref="GpuTriangleBatch"/> geometry and texture cache identities.</summary>
public sealed class GpuSceneMeshDraw
{
    public GpuTriangleBatch Batch { get; }
    public GpuEngineeringMaterial Material { get; }
    public bool IsOverlay { get; }

    public GpuSceneMeshDraw(GpuTriangleBatch batch, GpuEngineeringMaterial material, bool isOverlay = false)
    {
        Batch = batch ?? throw new ArgumentNullException(nameof(batch));
        Material = material;
        IsOverlay = isOverlay;
    }
}

/// <summary>Hardware-instanced mesh draw sharing one immutable prototype geometry with per-instance transforms and colors.</summary>
public sealed class GpuInstancedMeshDraw
{
    public GpuTriangleBatch Prototype { get; }
    public GpuEngineeringMaterial Material { get; }
    public ReadOnlyMemory<Matrix4x4> InstanceWorlds { get; }
    public ReadOnlyMemory<Vector4> InstanceColors { get; }
    public int InstanceCount => InstanceWorlds.Length;

    public GpuInstancedMeshDraw(
        GpuTriangleBatch prototype,
        GpuEngineeringMaterial material,
        ReadOnlyMemory<Matrix4x4> instanceWorlds,
        ReadOnlyMemory<Vector4> instanceColors)
    {
        Prototype = prototype ?? throw new ArgumentNullException(nameof(prototype));
        if (instanceWorlds.Length == 0 || instanceWorlds.Length != instanceColors.Length)
            throw new ArgumentOutOfRangeException(nameof(instanceWorlds));
        Material = material;
        InstanceWorlds = instanceWorlds;
        InstanceColors = instanceColors;
    }
}

/// <summary>Line list or line strip primitive draw. Vertex ABI: position3, color4 (7 floats / 28 bytes per vertex).</summary>
public sealed class GpuLineDraw
{
    public const int VertexFloats = 7;
    public const int VertexStride = 28;

    public long ResourceId { get; }
    public ReadOnlyMemory<float> Vertices { get; }
    public Matrix4x4 World { get; }
    public GpuPrimitiveTopology Topology { get; }
    public float LineWidth { get; }
    public bool DepthTest { get; }
    public int VertexCount => Vertices.Length / VertexFloats;

    public GpuLineDraw(long resourceId, ReadOnlyMemory<float> vertices, Matrix4x4 world, GpuPrimitiveTopology topology, float lineWidth = 1f, bool depthTest = true)
    {
        if (resourceId <= 0) throw new ArgumentOutOfRangeException(nameof(resourceId));
        if (topology != GpuPrimitiveTopology.LineList && topology != GpuPrimitiveTopology.LineStrip)
            throw new ArgumentOutOfRangeException(nameof(topology));
        if (vertices.Length == 0 || vertices.Length % VertexFloats != 0)
            throw new ArgumentOutOfRangeException(nameof(vertices));
        var count = vertices.Length / VertexFloats;
        if (topology == GpuPrimitiveTopology.LineList && (count < 2 || count % 2 != 0))
            throw new ArgumentOutOfRangeException(nameof(vertices));
        if (topology == GpuPrimitiveTopology.LineStrip && count < 2)
            throw new ArgumentOutOfRangeException(nameof(vertices));
        GpuTriangleBatch.ValidateWorld(world);
        if (float.IsNaN(lineWidth) || float.IsInfinity(lineWidth) || lineWidth <= 0f || lineWidth > 64f)
            throw new ArgumentOutOfRangeException(nameof(lineWidth));

        ResourceId = resourceId;
        Vertices = vertices;
        World = world;
        Topology = topology;
        LineWidth = lineWidth;
        DepthTest = depthTest;
    }
}

/// <summary>Point cloud draw. Vertex ABI: position3, color4 (7 floats / 28 bytes per vertex).</summary>
public sealed class GpuPointDraw
{
    public const int VertexFloats = 7;
    public const int VertexStride = 28;

    public long ResourceId { get; }
    public ReadOnlyMemory<float> Vertices { get; }
    public Matrix4x4 World { get; }
    public float PointSize { get; }
    public bool DepthTest { get; }
    public int PointCount => Vertices.Length / VertexFloats;

    public GpuPointDraw(long resourceId, ReadOnlyMemory<float> vertices, Matrix4x4 world, float pointSize = 3f, bool depthTest = true)
    {
        if (resourceId <= 0) throw new ArgumentOutOfRangeException(nameof(resourceId));
        if (vertices.Length == 0 || vertices.Length % VertexFloats != 0)
            throw new ArgumentOutOfRangeException(nameof(vertices));
        GpuTriangleBatch.ValidateWorld(world);
        if (float.IsNaN(pointSize) || float.IsInfinity(pointSize) || pointSize <= 0f || pointSize > 128f)
            throw new ArgumentOutOfRangeException(nameof(pointSize));

        ResourceId = resourceId;
        Vertices = vertices;
        World = world;
        PointSize = pointSize;
        DepthTest = depthTest;
    }
}

/// <summary>Immutable graphics-only multi-primitive 3D frame submission.
/// Carries meshes, instanced meshes, CAD lines/grids/gizmos, point clouds, section clip planes, and multi-light PBR settings.</summary>
public sealed class GpuScene3DSubmission
{
    public const int MaxClipPlanes = 6;
    public const int MaxLights = 4;

    public Matrix4x4 ViewProjection { get; }
    public Vector3 CameraPosition { get; }
    public bool ReversedZ { get; }
    public Vector3 AmbientSkyColor { get; }
    public Vector3 AmbientGroundColor { get; }
    public float AmbientIntensity { get; }
    public IReadOnlyList<Vector4> ClipPlanes { get; }
    public IReadOnlyList<GpuLightParameters> Lights { get; }
    public IReadOnlyList<GpuSceneMeshDraw> Meshes { get; }
    public IReadOnlyList<GpuInstancedMeshDraw> InstancedMeshes { get; }
    public IReadOnlyList<GpuLineDraw> Lines { get; }
    public IReadOnlyList<GpuPointDraw> Points { get; }
    public Matrix4x4? ShadowViewProjection { get; }
    public bool HasShadows => ShadowViewProjection.HasValue;
    public float ShadowBias { get; }
    public float ShadowStrength { get; }

    public GpuScene3DSubmission(
        Matrix4x4 viewProjection,
        Vector3 cameraPosition = default,
        bool reversedZ = false,
        Vector3? ambientSkyColor = null,
        Vector3? ambientGroundColor = null,
        float ambientIntensity = 0.35f,
        IReadOnlyList<Vector4>? clipPlanes = null,
        IReadOnlyList<GpuLightParameters>? lights = null,
        IReadOnlyList<GpuSceneMeshDraw>? meshes = null,
        IReadOnlyList<GpuInstancedMeshDraw>? instancedMeshes = null,
        IReadOnlyList<GpuLineDraw>? lines = null,
        IReadOnlyList<GpuPointDraw>? points = null,
        Matrix4x4? shadowViewProjection = null,
        float shadowBias = 0.0025f,
        float shadowStrength = 0.65f)
    {
        GpuTriangleBatch.ValidateViewProjection(viewProjection);
        if (shadowViewProjection is { } svp) GpuTriangleBatch.ValidateViewProjection(svp);
        if (float.IsNaN(shadowBias) || float.IsInfinity(shadowBias) || shadowBias < 0f || shadowBias > 0.1f)
            throw new ArgumentOutOfRangeException(nameof(shadowBias));
        if (float.IsNaN(shadowStrength) || float.IsInfinity(shadowStrength) || shadowStrength < 0f || shadowStrength > 1f)
            throw new ArgumentOutOfRangeException(nameof(shadowStrength));
        if (float.IsNaN(cameraPosition.X) || float.IsInfinity(cameraPosition.X) ||
            float.IsNaN(cameraPosition.Y) || float.IsInfinity(cameraPosition.Y) ||
            float.IsNaN(cameraPosition.Z) || float.IsInfinity(cameraPosition.Z))
            throw new ArgumentOutOfRangeException(nameof(cameraPosition));
        if (float.IsNaN(ambientIntensity) || float.IsInfinity(ambientIntensity) || ambientIntensity < 0f || ambientIntensity > 8f)
            throw new ArgumentOutOfRangeException(nameof(ambientIntensity));

        var clips = clipPlanes ?? Array.Empty<Vector4>();
        if (clips.Count > MaxClipPlanes) throw new ArgumentOutOfRangeException(nameof(clipPlanes));
        var lightList = lights ?? Array.Empty<GpuLightParameters>();
        if (lightList.Count > MaxLights) throw new ArgumentOutOfRangeException(nameof(lights));

        ViewProjection = viewProjection;
        CameraPosition = cameraPosition;
        ReversedZ = reversedZ;
        AmbientSkyColor = ambientSkyColor ?? new Vector3(0.85f, 0.90f, 0.98f);
        AmbientGroundColor = ambientGroundColor ?? new Vector3(0.25f, 0.27f, 0.30f);
        AmbientIntensity = ambientIntensity;
        ClipPlanes = clips;
        Lights = lightList;
        Meshes = meshes ?? Array.Empty<GpuSceneMeshDraw>();
        InstancedMeshes = instancedMeshes ?? Array.Empty<GpuInstancedMeshDraw>();
        Lines = lines ?? Array.Empty<GpuLineDraw>();
        Points = points ?? Array.Empty<GpuPointDraw>();
        ShadowViewProjection = shadowViewProjection;
        ShadowBias = shadowBias;
        ShadowStrength = shadowStrength;
    }

    public void Validate(int maximumBatches = 16384, long maximumStagingBytes = 256L * 1024 * 1024)
    {
        if (maximumBatches < 1 || maximumStagingBytes < 1024)
            throw new ArgumentOutOfRangeException(nameof(maximumBatches));
        var totalDraws = checked(Meshes.Count + InstancedMeshes.Count + Lines.Count + Points.Count);
        if (totalDraws > maximumBatches)
            throw new InvalidOperationException($"Scene3D submission batch budget exceeded ({maximumBatches}).");

        long bytes = 0;
        for (var i = 0; i < Meshes.Count; i++)
        {
            var m = Meshes[i] ?? throw new ArgumentException("Null mesh draw.");
            bytes = checked(bytes + (long)m.Batch.Vertices.Length * 4 + (long)m.Batch.Indices.Length * 4 + (m.Batch.Texture?.Pixels.Length ?? 0) + (m.Material.NormalTexture?.Pixels.Length ?? 0));
            if (bytes > maximumStagingBytes) throw new InvalidOperationException($"Scene3D staging budget exceeded ({maximumStagingBytes} bytes).");
        }
        for (var i = 0; i < InstancedMeshes.Count; i++)
        {
            var inst = InstancedMeshes[i] ?? throw new ArgumentException("Null instanced draw.");
            bytes = checked(bytes + (long)inst.Prototype.Vertices.Length * 4 + (long)inst.Prototype.Indices.Length * 4 + (inst.Prototype.Texture?.Pixels.Length ?? 0) + (inst.Material.NormalTexture?.Pixels.Length ?? 0) + (long)inst.InstanceCount * 80);
            if (bytes > maximumStagingBytes) throw new InvalidOperationException($"Scene3D staging budget exceeded ({maximumStagingBytes} bytes).");
        }
        for (var i = 0; i < Lines.Count; i++)
        {
            var line = Lines[i] ?? throw new ArgumentException("Null line draw.");
            bytes = checked(bytes + (long)line.Vertices.Length * 4);
            if (bytes > maximumStagingBytes) throw new InvalidOperationException($"Scene3D staging budget exceeded ({maximumStagingBytes} bytes).");
        }
        for (var i = 0; i < Points.Count; i++)
        {
            var pt = Points[i] ?? throw new ArgumentException("Null point draw.");
            bytes = checked(bytes + (long)pt.Vertices.Length * 4);
            if (bytes > maximumStagingBytes) throw new InvalidOperationException($"Scene3D staging budget exceeded ({maximumStagingBytes} bytes).");
        }
    }

    /// <summary>Expands mesh and instanced draws into legacy <see cref="GpuTriangleBatch"/> instances for fallback backends.</summary>
    public IReadOnlyList<GpuTriangleBatch> ToLegacyTriangleBatches(int maxBatches = 1024, long maxStagingBytes = 32L * 1024 * 1024)
    {
        var result = new List<GpuTriangleBatch>(Meshes.Count);
        long bytes = 0;
        for (var i = 0; i < Meshes.Count && result.Count < maxBatches; i++)
        {
            var b = Meshes[i].Batch;
            var size = (long)b.Vertices.Length * 4 + (long)b.Indices.Length * 4 + (b.Texture?.Pixels.Length ?? 0);
            if (bytes + size > maxStagingBytes) break;
            bytes += size;
            result.Add(b);
        }
        for (var i = 0; i < InstancedMeshes.Count && result.Count < maxBatches; i++)
        {
            var inst = InstancedMeshes[i];
            var proto = inst.Prototype;
            var protoSize = (long)proto.Vertices.Length * 4 + (long)proto.Indices.Length * 4 + (proto.Texture?.Pixels.Length ?? 0);
            var worlds = inst.InstanceWorlds.Span;
            for (var j = 0; j < worlds.Length && result.Count < maxBatches; j++)
            {
                if (bytes + protoSize > maxStagingBytes) break;
                bytes += protoSize;
                result.Add(proto.WithWorld(proto.World * worlds[j]));
            }
        }
        return result;
    }
}

/// <summary>Optional multi-primitive industrial 3D surface feature extending <see cref="IGpuTriangleSurfaceFeature"/>.
/// Graphics only: no scene graph or engine dependency. Backends that only implement <see cref="IGpuTriangleSurfaceFeature"/>
/// automatically receive legacy triangle fallback.</summary>
public interface IGpuScene3DSurfaceFeature : IGpuTriangleSurfaceFeature
{
    GpuScene3DCapabilities SceneCapabilities { get; }

    void RenderScene(GpuSurfaceWriteFrame target, GpuScene3DSubmission submission, bool transparent);
}
