using System.Numerics;

namespace MicroSugar.Mxui.Rendering.ThreeD;

public enum MaterialShadingModel
{
    BasicLambert,
    Unlit,
    PbrMetallicRoughness,
    ScalarColormap
}

public enum MaterialAlphaMode
{
    Opaque,
    Mask,
    Blend
}

public enum CullMode3D
{
    None,
    Back,
    Front
}

public enum PolygonFillMode3D
{
    Fill,
    Wireframe,
    FillWithWireframe
}

public enum TextureFilter3D
{
    Nearest,
    Linear,
    LinearMipmapLinear
}

public enum TextureWrap3D
{
    ClampToEdge,
    Repeat,
    MirroredRepeat
}

public enum ScalarColormap3D
{
    Viridis,
    Turbo,
    Plasma,
    Jet,
    Grayscale
}

public enum LightKind3D
{
    Directional,
    Point,
    Spot
}

public enum Render3DPassKind
{
    Shadow,
    Opaque,
    Skybox,
    Transparent,
    Overlay,
    PostProcess
}

public enum Render3DFrameMode
{
    OnDemand,
    Continuous
}

/// <summary>Immutable texture sampler state declaration.</summary>
public sealed class Sampler3D : IEquatable<Sampler3D>
{
    public static Sampler3D Default { get; } = new(TextureFilter3D.Linear, TextureFilter3D.Linear, TextureWrap3D.ClampToEdge, TextureWrap3D.ClampToEdge);
    public static Sampler3D RepeatLinear { get; } = new(TextureFilter3D.LinearMipmapLinear, TextureFilter3D.Linear, TextureWrap3D.Repeat, TextureWrap3D.Repeat, 4);

    public TextureFilter3D MinFilter { get; }
    public TextureFilter3D MagFilter { get; }
    public TextureWrap3D WrapU { get; }
    public TextureWrap3D WrapV { get; }
    public int MaxAnisotropy { get; }

    public Sampler3D(
        TextureFilter3D minFilter = TextureFilter3D.Linear,
        TextureFilter3D magFilter = TextureFilter3D.Linear,
        TextureWrap3D wrapU = TextureWrap3D.ClampToEdge,
        TextureWrap3D wrapV = TextureWrap3D.ClampToEdge,
        int maxAnisotropy = 1)
    {
        if (!Enum.IsDefined(typeof(TextureFilter3D), minFilter) || !Enum.IsDefined(typeof(TextureFilter3D), magFilter) ||
            !Enum.IsDefined(typeof(TextureWrap3D), wrapU) || !Enum.IsDefined(typeof(TextureWrap3D), wrapV))
            throw new ArgumentOutOfRangeException(nameof(minFilter));
        if (maxAnisotropy < 1 || maxAnisotropy > 16)
            throw new ArgumentOutOfRangeException(nameof(maxAnisotropy));
        MinFilter = minFilter;
        MagFilter = magFilter;
        WrapU = wrapU;
        WrapV = wrapV;
        MaxAnisotropy = maxAnisotropy;
    }

    public bool Equals(Sampler3D? other) =>
        other is not null && MinFilter == other.MinFilter && MagFilter == other.MagFilter &&
        WrapU == other.WrapU && WrapV == other.WrapV && MaxAnisotropy == other.MaxAnisotropy;
    public override bool Equals(object? obj) => Equals(obj as Sampler3D);
    public override int GetHashCode() => unchecked(((((((int)MinFilter * 397) ^ (int)MagFilter) * 397 ^ (int)WrapU) * 397 ^ (int)WrapV) * 397) ^ MaxAnisotropy);
}

/// <summary>Immutable 3D material supporting BasicLambert, Unlit, PBR metallic-roughness,
/// CAE scalar colormaps, wireframe overlays, X-Ray transparency, and selection outlines.</summary>
public sealed class Material3D
{
    public static Material3D Default { get; } = new();

    public MaterialShadingModel ShadingModel { get; }
    public Vector4 BaseColor { get; }
    public GpuTextureData? BaseColorTexture { get; }
    public Sampler3D BaseColorSampler { get; }
    public float MetallicFactor { get; }
    public float RoughnessFactor { get; }
    public GpuTextureData? MetallicRoughnessTexture { get; }
    public GpuTextureData? NormalTexture { get; }
    public float NormalScale { get; }
    public GpuTextureData? OcclusionTexture { get; }
    public float OcclusionStrength { get; }
    public Vector3 EmissiveFactor { get; }
    public GpuTextureData? EmissiveTexture { get; }
    public MaterialAlphaMode AlphaMode { get; }
    public float AlphaCutoff { get; }
    public CullMode3D CullMode { get; }
    public PolygonFillMode3D PolygonMode { get; }
    public float DepthBias { get; }
    public Vector4 WireframeColor { get; }
    public float XRayOpacity { get; }
    public Vector4? OutlineColor { get; }
    public float OutlineWidth { get; }
    public float ScalarMin { get; }
    public float ScalarMax { get; }
    public ScalarColormap3D Colormap { get; }
    public Vector3 LightDirection { get; }
    public float LightIntensity { get; }
    public float Ambient { get; }

    public Material3D(
        MaterialShadingModel shadingModel = MaterialShadingModel.BasicLambert,
        Vector4? baseColor = null,
        GpuTextureData? baseColorTexture = null,
        Sampler3D? baseColorSampler = null,
        float metallicFactor = 0f,
        float roughnessFactor = 0.5f,
        GpuTextureData? metallicRoughnessTexture = null,
        GpuTextureData? normalTexture = null,
        float normalScale = 1f,
        GpuTextureData? occlusionTexture = null,
        float occlusionStrength = 1f,
        Vector3? emissiveFactor = null,
        GpuTextureData? emissiveTexture = null,
        MaterialAlphaMode alphaMode = MaterialAlphaMode.Opaque,
        float alphaCutoff = 0.5f,
        CullMode3D cullMode = CullMode3D.None,
        PolygonFillMode3D polygonMode = PolygonFillMode3D.Fill,
        float depthBias = 0f,
        Vector4? wireframeColor = null,
        float xRayOpacity = 1f,
        Vector4? outlineColor = null,
        float outlineWidth = 0f,
        float scalarMin = 0f,
        float scalarMax = 1f,
        ScalarColormap3D colormap = ScalarColormap3D.Turbo,
        Vector3? lightDirection = null,
        float lightIntensity = 1f,
        float ambient = 0.35f)
    {
        if (!Enum.IsDefined(typeof(MaterialShadingModel), shadingModel)) throw new ArgumentOutOfRangeException(nameof(shadingModel));
        if (!Enum.IsDefined(typeof(MaterialAlphaMode), alphaMode)) throw new ArgumentOutOfRangeException(nameof(alphaMode));
        if (!Enum.IsDefined(typeof(CullMode3D), cullMode)) throw new ArgumentOutOfRangeException(nameof(cullMode));
        if (!Enum.IsDefined(typeof(PolygonFillMode3D), polygonMode)) throw new ArgumentOutOfRangeException(nameof(polygonMode));
        if (!Enum.IsDefined(typeof(ScalarColormap3D), colormap)) throw new ArgumentOutOfRangeException(nameof(colormap));

        var color = baseColor ?? Vector4.One;
        ValidateColor(color, nameof(baseColor));
        var wfColor = wireframeColor ?? new Vector4(0.1f, 0.12f, 0.16f, 1f);
        ValidateColor(wfColor, nameof(wireframeColor));
        if (outlineColor is { } oc) ValidateColor(oc, nameof(outlineColor));

        ValidateUnit(metallicFactor, nameof(metallicFactor));
        ValidateUnit(roughnessFactor, nameof(roughnessFactor));
        ValidateUnit(occlusionStrength, nameof(occlusionStrength));
        ValidateUnit(alphaCutoff, nameof(alphaCutoff));
        ValidateUnit(xRayOpacity, nameof(xRayOpacity));
        ValidateUnit(ambient, nameof(ambient));

        if (!Finite(normalScale) || normalScale < 0 || normalScale > 10) throw new ArgumentOutOfRangeException(nameof(normalScale));
        if (!Finite(depthBias) || Math.Abs(depthBias) > 1000) throw new ArgumentOutOfRangeException(nameof(depthBias));
        if (!Finite(outlineWidth) || outlineWidth < 0 || outlineWidth > 32) throw new ArgumentOutOfRangeException(nameof(outlineWidth));
        if (!Finite(scalarMin) || !Finite(scalarMax) || scalarMax <= scalarMin) throw new ArgumentOutOfRangeException(nameof(scalarMax));
        if (!Finite(lightIntensity) || lightIntensity < 0 || lightIntensity > 16) throw new ArgumentOutOfRangeException(nameof(lightIntensity));

        var emissive = emissiveFactor ?? Vector3.Zero;
        if (!Bounds3D.Valid(emissive) || emissive.X < 0 || emissive.Y < 0 || emissive.Z < 0)
            throw new ArgumentOutOfRangeException(nameof(emissiveFactor));

        var light = lightDirection ?? Vector3.Normalize(new Vector3(0.45f, 0.75f, 0.55f));
        if (!Bounds3D.Valid(light) || light.LengthSquared() < 1e-12f)
            throw new ArgumentOutOfRangeException(nameof(lightDirection));

        ShadingModel = shadingModel;
        BaseColor = color;
        BaseColorTexture = baseColorTexture;
        BaseColorSampler = baseColorSampler ?? Sampler3D.Default;
        MetallicFactor = metallicFactor;
        RoughnessFactor = roughnessFactor;
        MetallicRoughnessTexture = metallicRoughnessTexture;
        NormalTexture = normalTexture;
        NormalScale = normalScale;
        OcclusionTexture = occlusionTexture;
        OcclusionStrength = occlusionStrength;
        EmissiveFactor = emissive;
        EmissiveTexture = emissiveTexture;
        AlphaMode = alphaMode;
        AlphaCutoff = alphaMode == MaterialAlphaMode.Mask ? alphaCutoff : 0f;
        CullMode = cullMode;
        PolygonMode = polygonMode;
        DepthBias = depthBias;
        WireframeColor = wfColor;
        XRayOpacity = xRayOpacity;
        OutlineColor = outlineColor;
        OutlineWidth = outlineWidth;
        ScalarMin = scalarMin;
        ScalarMax = scalarMax;
        Colormap = colormap;
        LightDirection = Vector3.Normalize(light);
        LightIntensity = lightIntensity;
        Ambient = ambient;
    }

    public bool IsTransparent => AlphaMode == MaterialAlphaMode.Blend || XRayOpacity < 0.999f;

    public Material3D WithBaseColor(Vector4 color) => new(
        ShadingModel, color, BaseColorTexture, BaseColorSampler, MetallicFactor, RoughnessFactor,
        MetallicRoughnessTexture, NormalTexture, NormalScale, OcclusionTexture, OcclusionStrength,
        EmissiveFactor, EmissiveTexture, AlphaMode, AlphaMode == MaterialAlphaMode.Mask ? AlphaCutoff : 0.5f,
        CullMode, PolygonMode, DepthBias, WireframeColor, XRayOpacity, OutlineColor, OutlineWidth,
        ScalarMin, ScalarMax, Colormap, LightDirection, LightIntensity, Ambient);

    public Material3D WithOutline(Vector4? color, float width = 2f) => new(
        ShadingModel, BaseColor, BaseColorTexture, BaseColorSampler, MetallicFactor, RoughnessFactor,
        MetallicRoughnessTexture, NormalTexture, NormalScale, OcclusionTexture, OcclusionStrength,
        EmissiveFactor, EmissiveTexture, AlphaMode, AlphaMode == MaterialAlphaMode.Mask ? AlphaCutoff : 0.5f,
        CullMode, PolygonMode, DepthBias, WireframeColor, XRayOpacity, color, color is null ? 0f : width,
        ScalarMin, ScalarMax, Colormap, LightDirection, LightIntensity, Ambient);

    /// <summary>Evaluates a deterministic RGB color in [0,1] for CAE scalar field visualization.</summary>
    public static Vector3 EvaluateColormap(ScalarColormap3D map, float normalized)
    {
        var t = Math.Max(0f, Math.Min(1f, float.IsNaN(normalized) ? 0f : normalized));
        return map switch
        {
            ScalarColormap3D.Grayscale => new(t, t, t),
            ScalarColormap3D.Jet => new(
                Clamp01(1.5f - Math.Abs(4f * t - 3f)),
                Clamp01(1.5f - Math.Abs(4f * t - 2f)),
                Clamp01(1.5f - Math.Abs(4f * t - 1f))),
            ScalarColormap3D.Viridis => SampleStops(t,
                new(0.267f, 0.005f, 0.329f), new(0.229f, 0.322f, 0.545f), new(0.128f, 0.567f, 0.551f),
                new(0.369f, 0.789f, 0.383f), new(0.993f, 0.906f, 0.144f)),
            ScalarColormap3D.Plasma => SampleStops(t,
                new(0.050f, 0.030f, 0.528f), new(0.494f, 0.012f, 0.658f), new(0.798f, 0.280f, 0.470f),
                new(0.973f, 0.580f, 0.254f), new(0.940f, 0.975f, 0.131f)),
            _ => SampleStops(t,
                new(0.190f, 0.072f, 0.232f), new(0.171f, 0.506f, 0.945f), new(0.180f, 0.847f, 0.440f),
                new(0.961f, 0.729f, 0.145f), new(0.706f, 0.016f, 0.149f))
        };

        static float Clamp01(float v) => Math.Max(0f, Math.Min(1f, v));
        static Vector3 SampleStops(float u, Vector3 c0, Vector3 c1, Vector3 c2, Vector3 c3, Vector3 c4)
        {
            var scaled = u * 4f;
            var seg = Math.Min(3, (int)Math.Floor(scaled));
            var f = scaled - seg;
            return seg switch
            {
                0 => Vector3.Lerp(c0, c1, f),
                1 => Vector3.Lerp(c1, c2, f),
                2 => Vector3.Lerp(c2, c3, f),
                _ => Vector3.Lerp(c3, c4, f)
            };
        }
    }

    private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    private static void ValidateUnit(float v, string name) { if (!Finite(v) || v < 0 || v > 1) throw new ArgumentOutOfRangeException(name); }
    private static void ValidateColor(Vector4 c, string name)
    {
        if (!Finite(c.X) || !Finite(c.Y) || !Finite(c.Z) || !Finite(c.W) ||
            c.X < 0 || c.X > 1 || c.Y < 0 || c.Y > 1 || c.Z < 0 || c.Z > 1 || c.W < 0 || c.W > 1)
            throw new ArgumentOutOfRangeException(name);
    }
}

/// <summary>Immutable light source descriptor (directional, point, or spot).</summary>
public sealed class Light3D
{
    public LightKind3D Kind { get; }
    public Vector3d Position { get; }
    public Vector3 Direction { get; }
    public Vector3 Color { get; }
    public float Intensity { get; }
    public float Range { get; }
    public float InnerConeAngle { get; }
    public float OuterConeAngle { get; }
    public bool CastsShadows { get; }
    public bool Enabled { get; }

    public Light3D(
        LightKind3D kind,
        Vector3d? position = null,
        Vector3? direction = null,
        Vector3? color = null,
        float intensity = 1f,
        float range = 25f,
        float innerConeAngle = 0.4f,
        float outerConeAngle = 0.65f,
        bool castsShadows = false,
        bool enabled = true)
    {
        if (!Enum.IsDefined(typeof(LightKind3D), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        var pos = position ?? Vector3d.Zero;
        if (!pos.IsFinite) throw new ArgumentOutOfRangeException(nameof(position));
        var dir = direction ?? new Vector3(0.45f, 0.75f, 0.55f);
        if (!Bounds3D.Valid(dir) || dir.LengthSquared() < 1e-12f) throw new ArgumentOutOfRangeException(nameof(direction));
        var col = color ?? Vector3.One;
        if (!Bounds3D.Valid(col) || col.X < 0 || col.Y < 0 || col.Z < 0) throw new ArgumentOutOfRangeException(nameof(color));
        if (float.IsNaN(intensity) || float.IsInfinity(intensity) || intensity < 0 || intensity > 1000) throw new ArgumentOutOfRangeException(nameof(intensity));
        if (float.IsNaN(range) || float.IsInfinity(range) || range <= 0) throw new ArgumentOutOfRangeException(nameof(range));
        if (float.IsNaN(innerConeAngle) || float.IsNaN(outerConeAngle) || innerConeAngle < 0 || outerConeAngle <= innerConeAngle || outerConeAngle >= 1.5707f)
            throw new ArgumentOutOfRangeException(nameof(outerConeAngle));

        Kind = kind;
        Position = pos;
        Direction = Vector3.Normalize(dir);
        Color = col;
        Intensity = intensity;
        Range = range;
        InnerConeAngle = innerConeAngle;
        OuterConeAngle = outerConeAngle;
        CastsShadows = castsShadows;
        Enabled = enabled;
    }

    public static Light3D CreateDirectional(Vector3 direction, Vector3? color = null, float intensity = 1f, bool castsShadows = false) =>
        new(LightKind3D.Directional, direction: direction, color: color, intensity: intensity, castsShadows: castsShadows);

    public static Light3D CreatePoint(Vector3d position, Vector3? color = null, float intensity = 1f, float range = 25f) =>
        new(LightKind3D.Point, position: position, color: color, intensity: intensity, range: range);

    public static Light3D CreateSpot(Vector3d position, Vector3 direction, Vector3? color = null, float intensity = 1f, float range = 25f, float innerCone = 0.35f, float outerCone = 0.6f, bool castsShadows = false) =>
        new(LightKind3D.Spot, position, direction, color, intensity, range, innerCone, outerCone, castsShadows);
}

/// <summary>Half-space section clipping plane: points with Dot(Normal, p) + Distance >= 0 remain visible.</summary>
public readonly struct ClipPlane3D : IEquatable<ClipPlane3D>
{
    public Vector3d Normal { get; }
    public double Distance { get; }
    public bool Enabled { get; }

    public ClipPlane3D(Vector3d normal, double distance, bool enabled = true)
    {
        if (!Vector3d.IsFiniteScalar(distance)) throw new ArgumentOutOfRangeException(nameof(distance));
        Normal = Vector3d.Normalize(normal);
        Distance = distance;
        Enabled = enabled;
    }

    public static ClipPlane3D FromPointAndNormal(Vector3d pointOnPlane, Vector3d normal, bool enabled = true)
    {
        if (!pointOnPlane.IsFinite) throw new ArgumentOutOfRangeException(nameof(pointOnPlane));
        var n = Vector3d.Normalize(normal);
        return new(n, -Vector3d.Dot(n, pointOnPlane), enabled);
    }

    public double SignedDistance(Vector3d worldPoint) => Vector3d.Dot(Normal, worldPoint) + Distance;
    public bool IsVisible(Vector3d worldPoint) => !Enabled || SignedDistance(worldPoint) >= -1e-9;

    public Vector4 ToCameraRelativeFloat4(Vector3d cameraWorldPosition)
    {
        // dot(N, p_cam + camPos) + D = dot(N, p_cam) + (dot(N, camPos) + D)
        var relativeD = Vector3d.Dot(Normal, cameraWorldPosition) + Distance;
        return new((float)Normal.X, (float)Normal.Y, (float)Normal.Z, (float)relativeD);
    }

    public bool Equals(ClipPlane3D other) => Normal.Equals(other.Normal) && Distance.Equals(other.Distance) && Enabled == other.Enabled;
    public override bool Equals(object? obj) => obj is ClipPlane3D other && Equals(other);
    public override int GetHashCode() => unchecked(((Normal.GetHashCode() * 397) ^ Distance.GetHashCode()) * 397 ^ Enabled.GetHashCode());
}

/// <summary>Explicit bounded scene budgets replacing a single fixed 1024-batch limit while preserving safety caps.</summary>
public sealed class Render3DSceneBudgets
{
    public const int AbsoluteMaxNodes = 262_144;
    public const int AbsoluteMaxBatches = 65_536;
    public const int AbsoluteMaxInstances = 1_048_576;
    public const long AbsoluteMaxStagingBytes = 1024L * 1024 * 1024;
    public const int MaxActiveClipPlanes = 6;
    public const int MaxActiveLights = 16;

    public static Render3DSceneBudgets Compact { get; } = new(4_096, 256, 4_096, 16L * 1024 * 1024);
    public static Render3DSceneBudgets Default { get; } = new(16_384, 1_024, 16_384, 32L * 1024 * 1024);
    public static Render3DSceneBudgets Industrial { get; } = new(131_072, 16_384, 262_144, 256L * 1024 * 1024);

    public int MaximumNodes { get; }
    public int MaximumBatches { get; }
    public int MaximumInstances { get; }
    public long MaximumStagingBytes { get; }

    public Render3DSceneBudgets(int maximumNodes = 16_384, int maximumBatches = 1_024, int maximumInstances = 16_384, long maximumStagingBytes = 32L * 1024 * 1024)
    {
        if (maximumNodes < 1 || maximumNodes > AbsoluteMaxNodes) throw new ArgumentOutOfRangeException(nameof(maximumNodes));
        if (maximumBatches < 1 || maximumBatches > AbsoluteMaxBatches) throw new ArgumentOutOfRangeException(nameof(maximumBatches));
        if (maximumInstances < 1 || maximumInstances > AbsoluteMaxInstances) throw new ArgumentOutOfRangeException(nameof(maximumInstances));
        if (maximumStagingBytes < 1024 || maximumStagingBytes > AbsoluteMaxStagingBytes) throw new ArgumentOutOfRangeException(nameof(maximumStagingBytes));
        MaximumNodes = maximumNodes;
        MaximumBatches = maximumBatches;
        MaximumInstances = maximumInstances;
        MaximumStagingBytes = maximumStagingBytes;
    }
}
