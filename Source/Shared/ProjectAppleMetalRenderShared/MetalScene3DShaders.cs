namespace MicroSugar.Mxui.Rendering.Metal;

/// <summary>MSL shaders for industrial multi-primitive rendering on Apple Metal / Skia Metal:
/// CAD lines, point clouds, hardware instancing, 6 clip planes, multi-light GGX PBR, and engineering overlays.</summary>
internal static class MetalScene3DShaders
{
    internal const string Source = """
#include <metal_stdlib>
using namespace metal;

struct MeshVertex {
    packed_float3 position;
    packed_float3 normal;
    packed_float4 color;
    packed_float2 uv;
};

struct LinePointVertex {
    packed_float3 position;
    packed_float4 color;
};

struct InstanceData {
    float4x4 world;
    float4 color;
};

struct LightData {
    float4 posDir;
    float4 colorInt;
    float4 spotRange;
    float4 coneFlags;
};

struct SceneFrameUniforms {
    float4x4 viewProjection;
    float4x4 shadowViewProjection;
    float4 cameraPos;
    float4 ambientSky;
    float4 ambientGround;
    float4 counts;       // x=clipCount, y=lightCount, z=pointSize, w=reserved
    float4 shadowParams; // x=enabled, y=bias, z=strength, w=texelSize
    float4 clipPlanes[6];
    LightData lights[4];
};

struct SceneDrawUniforms {
    float4x4 world;
    float4x4 normalTransform;
    float4 tint;
    float4 pbrParams;      // x=metallic, y=roughness, z=shadingMode, w=alphaCutoff
    float4 emissiveBlend;  // xyz=emissive, w=blendFlag
    float4 normalParams;   // x=normalScale, yzw=reserved
};

struct MeshOut {
    float4 position [[position]];
    float3 worldPos;
    float3 normal;
    float4 color;
    float2 uv;
};

struct ShadowOut {
    float4 position [[position]];
    float3 worldPos;
};

struct LinePointOut {
    float4 position [[position]];
    float pointSize [[point_size]];
    float3 worldPos;
    float4 color;
};

vertex ShadowOut sceneShadowVertex(
    const device MeshVertex* vertices [[buffer(0)]],
    constant SceneFrameUniforms& frame [[buffer(1)]],
    constant SceneDrawUniforms& draw [[buffer(2)]],
    uint vid [[vertex_id]])
{
    MeshVertex v = vertices[vid];
    float4 wp = draw.world * float4(float3(v.position), 1.0);
    ShadowOut o;
    o.position = frame.shadowViewProjection * wp;
    o.worldPos = wp.xyz;
    return o;
}

vertex ShadowOut sceneShadowInstancedVertex(
    const device MeshVertex* vertices [[buffer(0)]],
    constant SceneFrameUniforms& frame [[buffer(1)]],
    constant SceneDrawUniforms& draw [[buffer(2)]],
    const device InstanceData* instances [[buffer(3)]],
    uint vid [[vertex_id]],
    uint iid [[instance_id]])
{
    MeshVertex v = vertices[vid];
    InstanceData inst = instances[iid];
    float4 wp = inst.world * float4(float3(v.position), 1.0);
    ShadowOut o;
    o.position = frame.shadowViewProjection * wp;
    o.worldPos = wp.xyz;
    return o;
}

fragment void sceneShadowFragment(
    ShadowOut in [[stage_in]],
    constant SceneFrameUniforms& frame [[buffer(1)]])
{
    int clipCount = int(frame.counts.x + 0.5);
    for (int i = 0; i < 6; i++) {
        if (i < clipCount && dot(frame.clipPlanes[i].xyz, in.worldPos) + frame.clipPlanes[i].w < 0.0)
            discard_fragment();
    }
}

vertex MeshOut sceneMeshVertex(
    const device MeshVertex* vertices [[buffer(0)]],
    constant SceneFrameUniforms& frame [[buffer(1)]],
    constant SceneDrawUniforms& draw [[buffer(2)]],
    uint vid [[vertex_id]])
{
    MeshVertex v = vertices[vid];
    float4 wp = draw.world * float4(float3(v.position), 1.0);
    MeshOut o;
    o.position = frame.viewProjection * wp;
    o.worldPos = wp.xyz;
    float3x3 nm = float3x3(draw.normalTransform[0].xyz, draw.normalTransform[1].xyz, draw.normalTransform[2].xyz);
    o.normal = nm * float3(v.normal);
    o.color = float4(v.color) * draw.tint;
    o.uv = float2(v.uv);
    return o;
}

vertex MeshOut sceneMeshInstancedVertex(
    const device MeshVertex* vertices [[buffer(0)]],
    constant SceneFrameUniforms& frame [[buffer(1)]],
    constant SceneDrawUniforms& draw [[buffer(2)]],
    const device InstanceData* instances [[buffer(3)]],
    uint vid [[vertex_id]],
    uint iid [[instance_id]])
{
    MeshVertex v = vertices[vid];
    InstanceData inst = instances[iid];
    float4 wp = inst.world * float4(float3(v.position), 1.0);
    MeshOut o;
    o.position = frame.viewProjection * wp;
    o.worldPos = wp.xyz;
    float3x3 wm = float3x3(inst.world[0].xyz, inst.world[1].xyz, inst.world[2].xyz);
    o.normal = wm * float3(v.normal);
    o.color = float4(v.color) * draw.tint * inst.color;
    o.uv = float2(v.uv);
    return o;
}

static inline float distGGX(float NdotH, float rough) {
    float a = rough * rough;
    float a2 = a * a;
    float d = NdotH * NdotH * (a2 - 1.0) + 1.0;
    return a2 / max(3.14159265f * d * d, 1e-5f);
}

static inline float geomSchlick(float NdotX, float rough) {
    float r = rough + 1.0;
    float k = (r * r) * 0.125;
    return NdotX / max(NdotX * (1.0 - k) + k, 1e-5f);
}

static inline float3 evalProceduralStudioEnv(float3 R, float roughness, float3 sky, float3 ground) {
    float blur = roughness * roughness;
    float ry = R.y;
    float domeT = clamp(ry * 0.5f + 0.5f, 0.0f, 1.0f);
    float wrapSky = mix(smoothstep(0.08f, 0.72f, domeT), domeT, 0.35f + 0.45f * blur);
    float3 floorColor = mix(ground, sky, 0.22f);
    float3 baseEnv = mix(floorColor, sky, wrapSky);

    float zenithExp = mix(7.0f, 1.4f, blur);
    float overhead = pow(clamp(ry, 0.0f, 1.0f), zenithExp) * mix(0.85f, 0.25f, blur);

    float3 keyDir = float3(0.6797f, 0.2199f, 0.6997f);
    float3 fillDir = float3(-0.7621f, -0.1805f, 0.6217f);
    float panelExp = mix(6.0f, 1.6f, blur);
    float keyPanel = pow(clamp(dot(R, keyDir), 0.0f, 1.0f), panelExp) * mix(0.85f, 0.32f, blur);
    float fillPanel = pow(clamp(dot(R, fillDir), 0.0f, 1.0f), panelExp) * mix(0.55f, 0.24f, blur);

    float band = exp(-(ry + 0.12f) * (ry + 0.12f) * mix(7.0f, 1.8f, blur)) * mix(0.38f, 0.16f, blur);
    return baseEnv * (1.0f + band) + sky * (overhead + keyPanel) + mix(ground, sky, 0.75f) * fillPanel;
}

static inline float3 envBrdfApprox(float3 F0, float roughness, float NdotV) {
    const float4 c0 = float4(-1.0f, -0.0275f, -0.572f, 0.022f);
    const float4 c1 = float4( 1.0f,  0.0425f,  1.040f, -0.040f);
    float4 r = roughness * c0 + c1;
    float a004 = min(r.x * r.x, exp2(-9.28f * NdotV)) * r.x + r.y;
    float2 ab = float2(-1.04f, 1.04f) * a004 + r.zw;
    return F0 * ab.x + float3(ab.y);
}

static inline float3 perturbNormal(float3 N, float3 pos, float2 uv, float3 mapN, float scale) {
    float3 dp1 = dfdx(pos);
    float3 dp2 = dfdy(pos);
    float2 duv1 = dfdx(uv);
    float2 duv2 = dfdy(uv);
    float det = duv1.x * duv2.y - duv2.x * duv1.y;
    if (fabs(det) <= 1e-10f) return N;
    float invDet = 1.0f / det;
    float3 T = (dp1 * duv2.y - dp2 * duv1.y) * invDet;
    float3 B = (dp2 * duv1.x - dp1 * duv2.x) * invDet;
    T = T - N * dot(N, T);
    B = B - N * dot(N, B);
    float tLen = length(T);
    float bLen = length(B);
    if (tLen <= 1e-6f || bLen <= 1e-6f) return N;
    T /= tLen;
    B /= bLen;
    float3 nTS = mapN * 2.0f - 1.0f;
    nTS.xy *= scale;
    nTS = normalize(nTS);
    return normalize(T * nTS.x + B * nTS.y + N * nTS.z);
}

static inline float evalShadow(
    float3 worldPos,
    float NdotL,
    constant SceneFrameUniforms& frame,
    depth2d<float> shadowMap,
    sampler shadowSampler)
{
    if (frame.shadowParams.x < 0.5f) return 1.0f;
    float4 sc = frame.shadowViewProjection * float4(worldPos, 1.0f);
    float3 proj = sc.xyz / max(sc.w, 1e-6f);
    float2 uv = float2(proj.x * 0.5f + 0.5f, 0.5f - proj.y * 0.5f);
    if (uv.x < 0.002f || uv.x > 0.998f || uv.y < 0.002f || uv.y > 0.998f || proj.z < 0.0f || proj.z > 1.0f)
        return 1.0f;
    float bias = max(frame.shadowParams.y * (1.0f - NdotL), frame.shadowParams.y * 0.35f);
    float occ = 0.0f;
    float ts = frame.shadowParams.w;
    for (int dx = -1; dx <= 1; dx++) {
        for (int dy = -1; dy <= 1; dy++) {
            float d = shadowMap.sample(shadowSampler, uv + float2(float(dx), float(dy)) * ts);
            occ += ((proj.z - bias) > d) ? 1.0f : 0.0f;
        }
    }
    return mix(1.0f, 1.0f - frame.shadowParams.z, occ / 9.0f);
}

fragment float4 sceneMeshFragment(
    MeshOut in [[stage_in]],
    constant SceneFrameUniforms& frame [[buffer(1)]],
    constant SceneDrawUniforms& draw [[buffer(2)]],
    texture2d<float> image [[texture(0)]],
    depth2d<float> shadowMap [[texture(1)]],
    texture2d<float> normalMap [[texture(2)]],
    sampler imageSampler [[sampler(0)]],
    sampler shadowSampler [[sampler(1)]])
{
    int clipCount = int(frame.counts.x + 0.5);
    for (int i = 0; i < 6; i++) {
        if (i < clipCount && dot(frame.clipPlanes[i].xyz, in.worldPos) + frame.clipPlanes[i].w < 0.0)
            discard_fragment();
    }

    float4 baseSample = image.sample(imageSampler, in.uv) * in.color;
    if (baseSample.a < draw.pbrParams.w) discard_fragment();
    float alpha = draw.emissiveBlend.w > 0.5 ? clamp(baseSample.a, 0.0f, 1.0f) : 1.0f;
    float3 albedo = baseSample.rgb;

    if (draw.pbrParams.z > 0.5 && draw.pbrParams.z < 1.5) {
        float3 unlit = clamp(albedo + draw.emissiveBlend.xyz, 0.0f, 1.0f);
        return float4(unlit * alpha, alpha);
    }

    float3 N = length(in.normal) > 1e-6 ? normalize(in.normal) : float3(0.0, 1.0, 0.0);
    float3 V = normalize(frame.cameraPos.xyz - in.worldPos + float3(0.0, 0.0, 1e-6));
    if (dot(N, V) < 0.0) N = -N;
    if (draw.normalParams.x > 0.001f) {
        N = perturbNormal(N, in.worldPos, in.uv, normalMap.sample(imageSampler, in.uv).xyz, draw.normalParams.x);
    }

    float metallic = clamp(draw.pbrParams.x, 0.0f, 1.0f);
    float roughness = clamp(draw.pbrParams.y, 0.04f, 1.0f);
    float3 F0 = mix(float3(0.04), albedo, metallic);
    float NdotV = max(dot(N, V), 1e-4f);

    float hemi = N.y * 0.5f + 0.5f;
    float ambInt = max(frame.ambientSky.w, 0.0f);
    float3 diffuseEnv = mix(frame.ambientGround.xyz, frame.ambientSky.xyz, hemi) * ambInt;
    float3 total;
    if (draw.pbrParams.z > 1.5f) {
        float3 F_env = F0 + (max(float3(1.0f - roughness), F0) - F0) * pow(clamp(1.0f - NdotV, 0.0f, 1.0f), 5.0f);
        float3 kD_env = (1.0f - F_env) * (1.0f - metallic);
        float3 R = reflect(-V, N);
        float3 studioEnv = evalProceduralStudioEnv(R, roughness, frame.ambientSky.xyz, frame.ambientGround.xyz);
        float3 specBrdf = envBrdfApprox(F0, roughness, NdotV);
        float envScale = (ambInt * 3.40f) / (1.0f + ambInt * 0.62f);
        float3 specEnv = studioEnv * specBrdf * envScale;
        total = kD_env * albedo * diffuseEnv + specEnv;
    } else {
        total = albedo * diffuseEnv;
    }

    int lightCount = int(frame.counts.y + 0.5);
    for (int i = 0; i < 4; i++) {
        if (i >= lightCount || frame.lights[i].coneFlags.z < 0.5) continue;
        float3 L;
        float atten = 1.0;
        if (frame.lights[i].posDir.w < 0.5) {
            L = normalize(frame.lights[i].posDir.xyz);
        } else {
            float3 toLight = frame.lights[i].posDir.xyz - in.worldPos;
            float dist = length(toLight);
            L = toLight / max(dist, 1e-5f);
            float range = frame.lights[i].spotRange.w;
            if (range > 0.0) {
                float ratio = clamp(1.0f - (dist / range), 0.0f, 1.0f);
                atten = ratio * ratio;
            }
            if (frame.lights[i].posDir.w > 1.5) {
                float theta = dot(-L, normalize(frame.lights[i].spotRange.xyz));
                float eps = max(frame.lights[i].coneFlags.x - frame.lights[i].coneFlags.y, 1e-4f);
                atten *= clamp((theta - frame.lights[i].coneFlags.y) / eps, 0.0f, 1.0f);
            }
        }
        float NdotL = max(dot(N, L), 0.0f);
        if (NdotL <= 0.0) continue;
        float shadow = (i == 0 && frame.lights[i].posDir.w < 0.5)
            ? evalShadow(in.worldPos, NdotL, frame, shadowMap, shadowSampler)
            : 1.0f;
        float3 radiance = frame.lights[i].colorInt.xyz * frame.lights[i].colorInt.w * atten * shadow;

        if (draw.pbrParams.z > 1.5) {
            float3 H = normalize(V + L);
            float NdotH = max(dot(N, H), 0.0f);
            float HdotV = max(dot(H, V), 0.0f);
            float D = distGGX(NdotH, roughness);
            float G = geomSchlick(NdotV, roughness) * geomSchlick(NdotL, roughness);
            float3 F = F0 + (1.0 - F0) * pow(clamp(1.0f - HdotV, 0.0f, 1.0f), 5.0f);
            float3 spec = (D * G * F) / max(4.0f * NdotV * NdotL, 1e-4f);
            float3 kD = (1.0 - F) * (1.0 - metallic);
            total += (kD * albedo / 3.14159265f + spec) * radiance * NdotL;
        } else {
            total += albedo * radiance * NdotL;
        }
    }

    float3 rgb = total + draw.emissiveBlend.xyz;
    rgb = rgb / (rgb + float3(1.0)) * 1.15;
    rgb = clamp(rgb, 0.0f, 1.0f);
    return float4(rgb * alpha, alpha);
}

vertex LinePointOut linePointVertex(
    const device LinePointVertex* vertices [[buffer(0)]],
    constant SceneFrameUniforms& frame [[buffer(1)]],
    constant SceneDrawUniforms& draw [[buffer(2)]],
    uint vid [[vertex_id]])
{
    LinePointVertex v = vertices[vid];
    float4 wp = draw.world * float4(float3(v.position), 1.0);
    LinePointOut o;
    o.position = frame.viewProjection * wp;
    o.pointSize = frame.counts.z;
    o.worldPos = wp.xyz;
    o.color = float4(v.color);
    return o;
}

fragment float4 linePointFragment(
    LinePointOut in [[stage_in]],
    constant SceneFrameUniforms& frame [[buffer(1)]])
{
    int clipCount = int(frame.counts.x + 0.5);
    for (int i = 0; i < 6; i++) {
        if (i < clipCount && dot(frame.clipPlanes[i].xyz, in.worldPos) + frame.clipPlanes[i].w < 0.0)
            discard_fragment();
    }
    float a = clamp(in.color.a, 0.0f, 1.0f);
    return float4(in.color.rgb * a, a);
}
""";
}
