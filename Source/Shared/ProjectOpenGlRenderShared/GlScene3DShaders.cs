#if MXUI_3D_GL
namespace MicroSugar.Mxui.Rendering.ThreeD.OpenGL;
#elif MXUI_SKIA_GPU
namespace MicroSugar.Mxui.Rendering.Skia.Gpu;
#elif MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif

/// <summary>Runtime-compiled GLSL 150 / GLSL 300 es shaders for industrial multi-primitive rendering:
/// CAD lines, point clouds, hardware instancing, 6 clip planes, multi-light GGX PBR, and engineering overlays.</summary>
internal static class GlScene3DShaders
{
    private static string Header(bool es) => es ? "#version 300 es\nprecision highp float;\n" : "#version 150\n";

    internal static string LinePointVertex(bool es) => Header(es) + """
in vec3 position;
in vec4 color;
uniform mat4 world;
uniform mat4 viewProjection;
uniform float pointSize;
out vec4 vColor;
out vec3 vWorldPos;
void main() {
    vec4 wp = world * vec4(position, 1.0);
    vWorldPos = wp.xyz;
    vec4 p = viewProjection * wp;
    p.z = 2.0 * p.z - p.w;
    gl_Position = p;
    gl_PointSize = pointSize;
    vColor = color;
}
""";

    internal static string LinePointFragment(bool es) => Header(es) + """
in vec4 vColor;
in vec3 vWorldPos;
uniform int clipCount;
uniform vec4 clipPlanes[6];
out vec4 result;
void main() {
    for (int i = 0; i < 6; i++) {
        if (i < clipCount && dot(clipPlanes[i].xyz, vWorldPos) + clipPlanes[i].w < 0.0) discard;
    }
    float a = clamp(vColor.a, 0.0, 1.0);
    result = vec4(vColor.rgb * a, a);
}
""";

    internal static string SceneMeshVertex(bool es, bool instanced) => Header(es) + (instanced ? """
in vec3 position;
in vec3 normal;
in vec4 color;
in vec2 uv;
in vec4 instCol0;
in vec4 instCol1;
in vec4 instCol2;
in vec4 instCol3;
in vec4 instColor;
uniform mat4 viewProjection;
uniform vec4 tint;
out vec3 vWorldPos;
out vec3 vNormal;
out vec4 vColor;
out vec2 vUv;
void main() {
    mat4 w = mat4(instCol0, instCol1, instCol2, instCol3);
    vec4 wp = w * vec4(position, 1.0);
    vWorldPos = wp.xyz;
    vec4 p = viewProjection * wp;
    p.z = 2.0 * p.z - p.w;
    gl_Position = p;
    vNormal = mat3(w) * normal;
    vColor = color * tint * instColor;
    vUv = uv;
}
""" : """
in vec3 position;
in vec3 normal;
in vec4 color;
in vec2 uv;
uniform mat4 world;
uniform mat4 normalTransform;
uniform mat4 viewProjection;
uniform vec4 tint;
out vec3 vWorldPos;
out vec3 vNormal;
out vec4 vColor;
out vec2 vUv;
void main() {
    vec4 wp = world * vec4(position, 1.0);
    vWorldPos = wp.xyz;
    vec4 p = viewProjection * wp;
    p.z = 2.0 * p.z - p.w;
    gl_Position = p;
    vNormal = mat3(normalTransform) * normal;
    vColor = color * tint;
    vUv = uv;
}
""");

    internal static string SceneShadowVertex(bool es, bool instanced) => Header(es) + (instanced ? """
in vec3 position;
in vec4 instCol0;
in vec4 instCol1;
in vec4 instCol2;
in vec4 instCol3;
uniform mat4 shadowViewProjection;
out vec3 vWorldPos;
void main() {
    mat4 w = mat4(instCol0, instCol1, instCol2, instCol3);
    vec4 wp = w * vec4(position, 1.0);
    vWorldPos = wp.xyz;
    vec4 p = shadowViewProjection * wp;
    p.z = 2.0 * p.z - p.w;
    gl_Position = p;
}
""" : """
in vec3 position;
uniform mat4 world;
uniform mat4 shadowViewProjection;
out vec3 vWorldPos;
void main() {
    vec4 wp = world * vec4(position, 1.0);
    vWorldPos = wp.xyz;
    vec4 p = shadowViewProjection * wp;
    p.z = 2.0 * p.z - p.w;
    gl_Position = p;
}
""");

    internal static string SceneShadowFragment(bool es) => Header(es) + """
in vec3 vWorldPos;
uniform int clipCount;
uniform vec4 clipPlanes[6];
void main() {
    for (int i = 0; i < 6; i++) {
        if (i < clipCount && dot(clipPlanes[i].xyz, vWorldPos) + clipPlanes[i].w < 0.0) discard;
    }
}
""";

    internal static string SceneMeshFragment(bool es) => Header(es) + """
in vec3 vWorldPos;
in vec3 vNormal;
in vec4 vColor;
in vec2 vUv;
uniform sampler2D image;
uniform sampler2D shadowMap;
uniform sampler2D normalMap;
uniform mat4 shadowViewProjection;
uniform vec4 shadowParams;     // x=enabled, y=bias, z=strength, w=texelSize
uniform float normalScale;
uniform vec4 cameraPos;
uniform vec4 ambientSky;
uniform vec4 ambientGround;
uniform vec4 pbrParams;      // x=metallic, y=roughness, z=shadingMode(0=Lambert,1=Unlit,2=PBR), w=alphaCutoff
uniform vec4 emissiveBlend;  // xyz=emissive, w=blendFlag
uniform int clipCount;
uniform vec4 clipPlanes[6];
uniform int lightCount;
uniform vec4 lightPosDir[4];
uniform vec4 lightColorInt[4];
uniform vec4 lightSpotRange[4];
uniform vec4 lightConeFlags[4];
out vec4 result;

const float PI = 3.14159265359;

float distGGX(float NdotH, float rough) {
    float a = rough * rough;
    float a2 = a * a;
    float d = NdotH * NdotH * (a2 - 1.0) + 1.0;
    return a2 / max(PI * d * d, 1e-5);
}

float geomSchlick(float NdotX, float rough) {
    float r = rough + 1.0;
    float k = (r * r) * 0.125;
    return NdotX / max(NdotX * (1.0 - k) + k, 1e-5);
}

vec3 evalProceduralStudioEnv(vec3 R, float roughness, vec3 sky, vec3 ground) {
    float blur = roughness * roughness;
    float ry = R.y;
    float domeT = clamp(ry * 0.5 + 0.5, 0.0, 1.0);
    float wrapSky = mix(smoothstep(0.08, 0.72, domeT), domeT, 0.35 + 0.45 * blur);
    vec3 floorColor = mix(ground, sky, 0.22);
    vec3 baseEnv = mix(floorColor, sky, wrapSky);

    float zenithExp = mix(7.0, 1.4, blur);
    float overhead = pow(clamp(ry, 0.0, 1.0), zenithExp) * mix(0.85, 0.25, blur);

    vec3 keyDir = vec3(0.6797, 0.2199, 0.6997);
    vec3 fillDir = vec3(-0.7621, -0.1805, 0.6217);
    float panelExp = mix(6.0, 1.6, blur);
    float keyPanel = pow(clamp(dot(R, keyDir), 0.0, 1.0), panelExp) * mix(0.85, 0.32, blur);
    float fillPanel = pow(clamp(dot(R, fillDir), 0.0, 1.0), panelExp) * mix(0.55, 0.24, blur);

    float band = exp(-(ry + 0.12) * (ry + 0.12) * mix(7.0, 1.8, blur)) * mix(0.38, 0.16, blur);
    return baseEnv * (1.0 + band) + sky * (overhead + keyPanel) + mix(ground, sky, 0.75) * fillPanel;
}

vec3 envBrdfApprox(vec3 F0, float roughness, float NdotV) {
    const vec4 c0 = vec4(-1.0, -0.0275, -0.572, 0.022);
    const vec4 c1 = vec4( 1.0,  0.0425,  1.040, -0.040);
    vec4 r = roughness * c0 + c1;
    float a004 = min(r.x * r.x, exp2(-9.28 * NdotV)) * r.x + r.y;
    vec2 ab = vec2(-1.04, 1.04) * a004 + r.zw;
    return F0 * ab.x + vec3(ab.y);
}

vec3 perturbNormal(vec3 N, vec3 pos, vec2 uv, vec3 mapN, float scale) {
    vec3 dp1 = dFdx(pos);
    vec3 dp2 = dFdy(pos);
    vec2 duv1 = dFdx(uv);
    vec2 duv2 = dFdy(uv);
    float det = duv1.x * duv2.y - duv2.x * duv1.y;
    if (abs(det) <= 1e-10) return N;
    float invDet = 1.0 / det;
    vec3 T = (dp1 * duv2.y - dp2 * duv1.y) * invDet;
    vec3 B = (dp2 * duv1.x - dp1 * duv2.x) * invDet;
    T = T - N * dot(N, T);
    B = B - N * dot(N, B);
    float tLen = length(T);
    float bLen = length(B);
    if (tLen <= 1e-6 || bLen <= 1e-6) return N;
    T /= tLen;
    B /= bLen;
    vec3 nTS = mapN * 2.0 - 1.0;
    nTS.xy *= scale;
    nTS = normalize(nTS);
    return normalize(T * nTS.x + B * nTS.y + N * nTS.z);
}

float evalShadow(vec3 worldPos, float NdotL) {
    if (shadowParams.x < 0.5) return 1.0;
    vec4 sc = shadowViewProjection * vec4(worldPos, 1.0);
    vec3 proj = sc.xyz / max(sc.w, 1e-6);
    vec2 uv = proj.xy * 0.5 + 0.5;
    if (uv.x < 0.002 || uv.x > 0.998 || uv.y < 0.002 || uv.y > 0.998 || proj.z < 0.0 || proj.z > 1.0)
        return 1.0;
    float bias = max(shadowParams.y * (1.0 - NdotL), shadowParams.y * 0.35);
    float occ = 0.0;
    float ts = shadowParams.w;
    for (int dx = -1; dx <= 1; dx++) {
        for (int dy = -1; dy <= 1; dy++) {
            float d = texture(shadowMap, uv + vec2(float(dx), float(dy)) * ts).r;
            occ += ((proj.z - bias) > d) ? 1.0 : 0.0;
        }
    }
    return mix(1.0, 1.0 - shadowParams.z, occ / 9.0);
}

void main() {
    for (int i = 0; i < 6; i++) {
        if (i < clipCount && dot(clipPlanes[i].xyz, vWorldPos) + clipPlanes[i].w < 0.0) discard;
    }

    vec4 baseSample = texture(image, vUv) * vColor;
    if (baseSample.a < pbrParams.w) discard;
    float alpha = emissiveBlend.w > 0.5 ? clamp(baseSample.a, 0.0, 1.0) : 1.0;
    vec3 albedo = baseSample.rgb;

    if (pbrParams.z > 0.5 && pbrParams.z < 1.5) {
        vec3 unlit = clamp(albedo + emissiveBlend.xyz, 0.0, 1.0);
        result = vec4(unlit * alpha, alpha);
        return;
    }

    vec3 N = length(vNormal) > 1e-6 ? normalize(vNormal) : vec3(0.0, 1.0, 0.0);
    vec3 V = normalize(cameraPos.xyz - vWorldPos + vec3(0.0, 0.0, 1e-6));
    if (dot(N, V) < 0.0) N = -N;
    if (normalScale > 0.001) {
        N = perturbNormal(N, vWorldPos, vUv, texture(normalMap, vUv).xyz, normalScale);
    }

    float metallic = clamp(pbrParams.x, 0.0, 1.0);
    float roughness = clamp(pbrParams.y, 0.04, 1.0);
    vec3 F0 = mix(vec3(0.04), albedo, metallic);
    float NdotV = max(dot(N, V), 1e-4);

    float hemi = N.y * 0.5 + 0.5;
    float ambInt = max(ambientSky.w, 0.0);
    vec3 diffuseEnv = mix(ambientGround.xyz, ambientSky.xyz, hemi) * ambInt;
    vec3 total;
    if (pbrParams.z > 1.5) {
        vec3 F_env = F0 + (max(vec3(1.0 - roughness), F0) - F0) * pow(clamp(1.0 - NdotV, 0.0, 1.0), 5.0);
        vec3 kD_env = (1.0 - F_env) * (1.0 - metallic);
        vec3 R = reflect(-V, N);
        vec3 studioEnv = evalProceduralStudioEnv(R, roughness, ambientSky.xyz, ambientGround.xyz);
        vec3 specBrdf = envBrdfApprox(F0, roughness, NdotV);
        float envScale = (ambInt * 3.40) / (1.0 + ambInt * 0.62);
        vec3 specEnv = studioEnv * specBrdf * envScale;
        total = kD_env * albedo * diffuseEnv + specEnv;
    } else {
        total = albedo * diffuseEnv;
    }

    for (int i = 0; i < 4; i++) {
        if (i >= lightCount || lightConeFlags[i].z < 0.5) continue;
        vec3 L;
        float atten = 1.0;
        if (lightPosDir[i].w < 0.5) {
            L = normalize(lightPosDir[i].xyz);
        } else {
            vec3 toLight = lightPosDir[i].xyz - vWorldPos;
            float dist = length(toLight);
            L = toLight / max(dist, 1e-5);
            float range = lightSpotRange[i].w;
            if (range > 0.0) {
                float ratio = clamp(1.0 - (dist / range), 0.0, 1.0);
                atten = ratio * ratio;
            }
            if (lightPosDir[i].w > 1.5) {
                float theta = dot(-L, normalize(lightSpotRange[i].xyz));
                float eps = max(lightConeFlags[i].x - lightConeFlags[i].y, 1e-4);
                atten *= clamp((theta - lightConeFlags[i].y) / eps, 0.0, 1.0);
            }
        }
        float NdotL = max(dot(N, L), 0.0);
        if (NdotL <= 0.0) continue;
        float shadow = (i == 0 && lightPosDir[i].w < 0.5) ? evalShadow(vWorldPos, NdotL) : 1.0;
        vec3 radiance = lightColorInt[i].xyz * lightColorInt[i].w * atten * shadow;

        if (pbrParams.z > 1.5) {
            vec3 H = normalize(V + L);
            float NdotH = max(dot(N, H), 0.0);
            float HdotV = max(dot(H, V), 0.0);
            float D = distGGX(NdotH, roughness);
            float G = geomSchlick(NdotV, roughness) * geomSchlick(NdotL, roughness);
            vec3 F = F0 + (1.0 - F0) * pow(clamp(1.0 - HdotV, 0.0, 1.0), 5.0);
            vec3 spec = (D * G * F) / max(4.0 * NdotV * NdotL, 1e-4);
            vec3 kD = (1.0 - F) * (1.0 - metallic);
            total += (kD * albedo / PI + spec) * radiance * NdotL;
        } else {
            total += albedo * radiance * NdotL;
        }
    }

    vec3 rgb = total + emissiveBlend.xyz;
    // Mild filmic Reinhard clamp to keep industrial highlights readable without clipping.
    rgb = rgb / (rgb + vec3(1.0)) * 1.15;
    rgb = clamp(rgb, 0.0, 1.0);
    result = vec4(rgb * alpha, alpha);
}
""";
}
