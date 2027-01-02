#version 450
layout(location = 0) in vec3 vWorldPos;
layout(location = 1) in vec3 vNormal;
layout(location = 2) in vec4 vColor;
layout(location = 3) in vec2 vUv;

struct LightData {
    vec4 posDir;
    vec4 colorInt;
    vec4 spotRange;
    vec4 coneFlags;
};

layout(set = 0, binding = 0, std140) uniform SceneFrame {
    mat4 viewProjection;
    mat4 shadowViewProjection;
    vec4 cameraPos;
    vec4 ambientSky;
    vec4 ambientGround;
    vec4 counts;
    vec4 shadowParams;
    vec4 clipPlanes[6];
    LightData lights[4];
} frame;

layout(set = 0, binding = 1, std140) uniform SceneDraw {
    mat4 world;
    mat4 normalTransform;
    vec4 tint;
    vec4 pbrParams;
    vec4 emissiveBlend;
    vec4 normalParams;
} draw;

layout(set = 0, binding = 2) uniform sampler2D baseColorMap;
layout(set = 0, binding = 3) uniform sampler2D shadowMap;
layout(set = 0, binding = 4) uniform sampler2D normalMap;
layout(location = 0) out vec4 outputColor;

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
    if (frame.shadowParams.x < 0.5) return 1.0;
    vec4 sc = frame.shadowViewProjection * vec4(worldPos, 1.0);
    vec3 proj = sc.xyz / max(sc.w, 1e-6);
    vec2 uv = proj.xy * 0.5 + 0.5;
    if (uv.x < 0.002 || uv.x > 0.998 || uv.y < 0.002 || uv.y > 0.998 || proj.z < 0.0 || proj.z > 1.0)
        return 1.0;
    float bias = max(frame.shadowParams.y * (1.0 - NdotL), frame.shadowParams.y * 0.35);
    float occ = 0.0;
    float ts = frame.shadowParams.w;
    for (int dx = -1; dx <= 1; dx++) {
        for (int dy = -1; dy <= 1; dy++) {
            float d = texture(shadowMap, uv + vec2(float(dx), float(dy)) * ts).r;
            occ += ((proj.z - bias) > d) ? 1.0 : 0.0;
        }
    }
    return mix(1.0, 1.0 - frame.shadowParams.z, occ / 9.0);
}

void main() {
    int clipCount = int(frame.counts.x + 0.5);
    for (int i = 0; i < 6; i++) {
        if (i < clipCount && dot(frame.clipPlanes[i].xyz, vWorldPos) + frame.clipPlanes[i].w < 0.0)
            discard;
    }

    vec4 baseSample = texture(baseColorMap, vUv) * vColor;
    if (baseSample.a < draw.pbrParams.w) discard;
    float alpha = draw.emissiveBlend.w > 0.5 ? clamp(baseSample.a, 0.0, 1.0) : 1.0;
    vec3 albedo = baseSample.rgb;

    if (draw.pbrParams.z > 0.5 && draw.pbrParams.z < 1.5) {
        vec3 unlit = clamp(albedo + draw.emissiveBlend.xyz, 0.0, 1.0);
        outputColor = vec4(unlit * alpha, alpha);
        return;
    }

    vec3 N = length(vNormal) > 1e-6 ? normalize(vNormal) : vec3(0.0, 1.0, 0.0);
    vec3 V = normalize(frame.cameraPos.xyz - vWorldPos + vec3(0.0, 0.0, 1e-6));
    if (dot(N, V) < 0.0) N = -N;
    if (draw.normalParams.x > 0.001) {
        N = perturbNormal(N, vWorldPos, vUv, texture(normalMap, vUv).xyz, draw.normalParams.x);
    }

    float metallic = clamp(draw.pbrParams.x, 0.0, 1.0);
    float roughness = clamp(draw.pbrParams.y, 0.04, 1.0);
    vec3 F0 = mix(vec3(0.04), albedo, metallic);
    float NdotV = max(dot(N, V), 1e-4);

    float hemi = N.y * 0.5 + 0.5;
    float ambInt = max(frame.ambientSky.w, 0.0);
    vec3 diffuseEnv = mix(frame.ambientGround.xyz, frame.ambientSky.xyz, hemi) * ambInt;
    vec3 total;
    if (draw.pbrParams.z > 1.5) {
        vec3 F_env = F0 + (max(vec3(1.0 - roughness), F0) - F0) * pow(clamp(1.0 - NdotV, 0.0, 1.0), 5.0);
        vec3 kD_env = (1.0 - F_env) * (1.0 - metallic);
        vec3 R = reflect(-V, N);
        vec3 studioEnv = evalProceduralStudioEnv(R, roughness, frame.ambientSky.xyz, frame.ambientGround.xyz);
        vec3 specBrdf = envBrdfApprox(F0, roughness, NdotV);
        float envScale = (ambInt * 3.40) / (1.0 + ambInt * 0.62);
        vec3 specEnv = studioEnv * specBrdf * envScale;
        total = kD_env * albedo * diffuseEnv + specEnv;
    } else {
        total = albedo * diffuseEnv;
    }

    int lightCount = int(frame.counts.y + 0.5);
    for (int i = 0; i < 4; i++) {
        if (i >= lightCount || frame.lights[i].coneFlags.z < 0.5) continue;
        vec3 L;
        float atten = 1.0;
        if (frame.lights[i].posDir.w < 0.5) {
            L = normalize(frame.lights[i].posDir.xyz);
        } else {
            vec3 toLight = frame.lights[i].posDir.xyz - vWorldPos;
            float dist = length(toLight);
            L = toLight / max(dist, 1e-5);
            float range = frame.lights[i].spotRange.w;
            if (range > 0.0) {
                float ratio = clamp(1.0 - dist / range, 0.0, 1.0);
                atten = ratio * ratio;
            }
            if (frame.lights[i].posDir.w > 1.5) {
                float theta = dot(-L, normalize(frame.lights[i].spotRange.xyz));
                float eps = max(frame.lights[i].coneFlags.x - frame.lights[i].coneFlags.y, 1e-4);
                atten *= clamp((theta - frame.lights[i].coneFlags.y) / eps, 0.0, 1.0);
            }
        }
        float NdotL = max(dot(N, L), 0.0);
        if (NdotL <= 0.0) continue;
        float shadow = (i == 0 && frame.lights[i].posDir.w < 0.5) ? evalShadow(vWorldPos, NdotL) : 1.0;
        vec3 radiance = frame.lights[i].colorInt.xyz * frame.lights[i].colorInt.w * atten * shadow;

        if (draw.pbrParams.z > 1.5) {
            vec3 H = normalize(V + L);
            float D = distGGX(max(dot(N, H), 0.0), roughness);
            float G = geomSchlick(NdotV, roughness) * geomSchlick(NdotL, roughness);
            vec3 F = F0 + (1.0 - F0) * pow(clamp(1.0 - max(dot(H, V), 0.0), 0.0, 1.0), 5.0);
            vec3 spec = (D * G * F) / max(4.0 * NdotV * NdotL, 1e-4);
            vec3 kD = (1.0 - F) * (1.0 - metallic);
            total += (kD * albedo / PI + spec) * radiance * NdotL;
        } else {
            total += albedo * radiance * NdotL;
        }
    }

    vec3 rgb = total + draw.emissiveBlend.xyz;
    rgb = clamp(rgb / (rgb + vec3(1.0)) * 1.15, 0.0, 1.0);
    outputColor = vec4(rgb * alpha, alpha);
}
