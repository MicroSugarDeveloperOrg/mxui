// Industrial Scene3D HLSL 5.0 shader source for Direct3D 11 (compile offline on Windows with fxc /T vs_5_0 and /T ps_5_0).
// Vertex ABI matches BasicMesh (48B: POSITION float3@0, NORMAL float3@12, COLOR float4@24, TEXCOORD float2@40)
// and PositionColor (28B: POSITION float3@0, COLOR float4@12). Row-vector matrix convention matching System.Numerics.

struct LightData {
    float4 posDir;    // xyz = normalized dir toward light (w=0) or camera-relative pos (w=1 point, w=2 spot)
    float4 colorInt;  // rgb = color, w = intensity
    float4 spotRange; // xyz = spot aim dir, w = range
    float4 coneFlags; // x = innerCos, y = outerCos, z = enabled, w = reserved
};

cbuffer SceneFrameConstants : register(b0) {
    row_major float4x4 viewProjection;
    row_major float4x4 shadowViewProjection;
    float4 cameraPos;
    float4 ambientSky;     // rgb = sky, w = intensity
    float4 ambientGround;  // rgb = ground
    float4 counts;         // x = clipCount, y = lightCount, z = pointSize, w = reserved
    float4 shadowParams;   // x = enabled, y = bias, z = strength, w = texelSize
    float4 clipPlanes[6];
    LightData lights[4];
};

cbuffer SceneDrawConstants : register(b1) {
    row_major float4x4 world;
    row_major float4x4 normalTransform;
    float4 tint;
    float4 pbrParams;      // x = metallic, y = roughness, z = shadingMode (0=Lambert,1=Unlit,2=PBR), w = alphaCutoff
    float4 emissiveBlend;  // xyz = emissive, w = blendFlag
    float4 normalParams;   // x = normalScale, yzw = reserved
};

Texture2D baseColorMap : register(t0);
Texture2D<float> shadowMap : register(t1);
Texture2D normalMap : register(t2);
SamplerState linearSampler : register(s0);
SamplerState pointClampSampler : register(s1);

struct MeshVSIn {
    float3 position : POSITION;
    float3 normal   : NORMAL;
    float4 color    : COLOR;
    float2 uv       : TEXCOORD;
};

struct MeshInstancedVSIn {
    float3 position : POSITION;
    float3 normal   : NORMAL;
    float4 color    : COLOR;
    float2 uv       : TEXCOORD;
    float4 instRow0 : TEXCOORD1;
    float4 instRow1 : TEXCOORD2;
    float4 instRow2 : TEXCOORD3;
    float4 instRow3 : TEXCOORD4;
    float4 instCol  : TEXCOORD5;
};

struct MeshPSIn {
    float4 position : SV_POSITION;
    float3 worldPos : TEXCOORD0;
    float3 normal   : TEXCOORD1;
    float4 color    : COLOR;
    float2 uv       : TEXCOORD2;
};

struct LinePointVSIn {
    float3 position : POSITION;
    float4 color    : COLOR;
};

struct LinePointPSIn {
    float4 position : SV_POSITION;
    float3 worldPos : TEXCOORD0;
    float4 color    : COLOR;
};

static const float PI = 3.14159265f;

float DistGGX(float NdotH, float rough) {
    float a = rough * rough;
    float a2 = a * a;
    float d = NdotH * NdotH * (a2 - 1.0f) + 1.0f;
    return a2 / max(PI * d * d, 1e-5f);
}

float GeomSchlick(float NdotX, float rough) {
    float r = rough + 1.0f;
    float k = (r * r) * 0.125f;
    return NdotX / max(NdotX * (1.0f - k) + k, 1e-5f);
}

float3 EvalProceduralStudioEnv(float3 R, float roughness, float3 sky, float3 ground) {
    float blur = roughness * roughness;
    float ry = R.y;
    float domeT = saturate(ry * 0.5f + 0.5f);
    float wrapSky = lerp(smoothstep(0.08f, 0.72f, domeT), domeT, 0.35f + 0.45f * blur);
    float3 floorColor = lerp(ground, sky, 0.22f);
    float3 baseEnv = lerp(floorColor, sky, wrapSky);

    float zenithExp = lerp(7.0f, 1.4f, blur);
    float overhead = pow(saturate(ry), zenithExp) * lerp(0.85f, 0.25f, blur);

    float3 keyDir = float3(0.6797f, 0.2199f, 0.6997f);
    float3 fillDir = float3(-0.7621f, -0.1805f, 0.6217f);
    float panelExp = lerp(6.0f, 1.6f, blur);
    float keyPanel = pow(saturate(dot(R, keyDir)), panelExp) * lerp(0.85f, 0.32f, blur);
    float fillPanel = pow(saturate(dot(R, fillDir)), panelExp) * lerp(0.55f, 0.24f, blur);

    float band = exp(-(ry + 0.12f) * (ry + 0.12f) * lerp(7.0f, 1.8f, blur)) * lerp(0.38f, 0.16f, blur);
    return baseEnv * (1.0f + band) + sky * (overhead + keyPanel) + lerp(ground, sky, 0.75f) * fillPanel;
}

float3 EnvBrdfApprox(float3 F0, float roughness, float NdotV) {
    float4 c0 = float4(-1.0f, -0.0275f, -0.572f, 0.022f);
    float4 c1 = float4( 1.0f,  0.0425f,  1.040f, -0.040f);
    float4 r = roughness * c0 + c1;
    float a004 = min(r.x * r.x, exp2(-9.28f * NdotV)) * r.x + r.y;
    float2 ab = float2(-1.04f, 1.04f) * a004 + r.zw;
    return F0 * ab.x + float3(ab.y, ab.y, ab.y);
}

MeshPSIn MeshVS(MeshVSIn v) {
    MeshPSIn o;
    float4 wp = mul(float4(v.position, 1.0f), world);
    o.worldPos = wp.xyz;
    o.position = mul(wp, viewProjection);
    o.normal = mul(float4(v.normal, 0.0f), normalTransform).xyz;
    o.color = v.color * tint;
    o.uv = v.uv;
    return o;
}

MeshPSIn MeshInstancedVS(MeshInstancedVSIn v) {
    MeshPSIn o;
    float4x4 instWorld = float4x4(v.instRow0, v.instRow1, v.instRow2, v.instRow3);
    float4 wp = mul(float4(v.position, 1.0f), instWorld);
    o.worldPos = wp.xyz;
    o.position = mul(wp, viewProjection);
    o.normal = mul(float4(v.normal, 0.0f), instWorld).xyz;
    o.color = v.color * tint * v.instCol;
    o.uv = v.uv;
    return o;
}

float3 PerturbNormal(float3 N, float3 pos, float2 uv, float3 mapN, float scale) {
    float3 dp1 = ddx(pos);
    float3 dp2 = ddy(pos);
    float2 duv1 = ddx(uv);
    float2 duv2 = ddy(uv);
    float det = duv1.x * duv2.y - duv2.x * duv1.y;
    if (abs(det) <= 1e-10f) return N;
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

float EvalShadow(float3 worldPos, float NdotL) {
    if (shadowParams.x < 0.5f) return 1.0f;
    float4 sc = mul(float4(worldPos, 1.0f), shadowViewProjection);
    float3 proj = sc.xyz / max(sc.w, 1e-6f);
    float2 uv = float2(proj.x * 0.5f + 0.5f, 0.5f - proj.y * 0.5f);
    if (uv.x < 0.002f || uv.x > 0.998f || uv.y < 0.002f || uv.y > 0.998f || proj.z < 0.0f || proj.z > 1.0f)
        return 1.0f;
    float bias = max(shadowParams.y * (1.0f - NdotL), shadowParams.y * 0.35f);
    float occ = 0.0f;
    float ts = shadowParams.w;
    [unroll]
    for (int dx = -1; dx <= 1; dx++) {
        [unroll]
        for (int dy = -1; dy <= 1; dy++) {
            float d = shadowMap.SampleLevel(pointClampSampler, uv + float2((float)dx, (float)dy) * ts, 0).r;
            occ += ((proj.z - bias) > d) ? 1.0f : 0.0f;
        }
    }
    return lerp(1.0f, 1.0f - shadowParams.z, occ / 9.0f);
}

float4 MeshPS(MeshPSIn input) : SV_TARGET {
    int clipCount = (int)(counts.x + 0.5f);
    [unroll]
    for (int c = 0; c < 6; c++) {
        if (c < clipCount && dot(clipPlanes[c].xyz, input.worldPos) + clipPlanes[c].w < 0.0f)
            discard;
    }

    float4 baseSample = baseColorMap.Sample(linearSampler, input.uv) * input.color;
    if (baseSample.a < pbrParams.w) discard;
    float alpha = emissiveBlend.w > 0.5f ? saturate(baseSample.a) : 1.0f;
    float3 albedo = baseSample.rgb;

    if (pbrParams.z > 0.5f && pbrParams.z < 1.5f) {
        float3 unlit = saturate(albedo + emissiveBlend.xyz);
        return float4(unlit * alpha, alpha);
    }

    float3 N = length(input.normal) > 1e-6f ? normalize(input.normal) : float3(0.0f, 1.0f, 0.0f);
    float3 V = normalize(cameraPos.xyz - input.worldPos + float3(0.0f, 0.0f, 1e-6f));
    if (dot(N, V) < 0.0f) N = -N;
    if (normalParams.x > 0.001f) {
        N = PerturbNormal(N, input.worldPos, input.uv, normalMap.Sample(linearSampler, input.uv).xyz, normalParams.x);
    }

    float metallic = saturate(pbrParams.x);
    float roughness = clamp(pbrParams.y, 0.04f, 1.0f);
    float3 F0 = lerp(float3(0.04f, 0.04f, 0.04f), albedo, metallic);
    float NdotV = max(dot(N, V), 1e-4f);

    float hemi = N.y * 0.5f + 0.5f;
    float ambInt = max(ambientSky.w, 0.0f);
    float3 diffuseEnv = lerp(ambientGround.xyz, ambientSky.xyz, hemi) * ambInt;
    float3 total;
    if (pbrParams.z > 1.5f) {
        float oneMinusR = 1.0f - roughness;
        float3 F_env = F0 + (max(float3(oneMinusR, oneMinusR, oneMinusR), F0) - F0) * pow(saturate(1.0f - NdotV), 5.0f);
        float3 kD_env = (1.0f - F_env) * (1.0f - metallic);
        float3 R = reflect(-V, N);
        float3 studioEnv = EvalProceduralStudioEnv(R, roughness, ambientSky.xyz, ambientGround.xyz);
        float3 specBrdf = EnvBrdfApprox(F0, roughness, NdotV);
        float envScale = (ambInt * 3.40f) / (1.0f + ambInt * 0.62f);
        float3 specEnv = studioEnv * specBrdf * envScale;
        total = kD_env * albedo * diffuseEnv + specEnv;
    } else {
        total = albedo * diffuseEnv;
    }

    int lightCount = (int)(counts.y + 0.5f);
    [unroll]
    for (int i = 0; i < 4; i++) {
        if (i >= lightCount || lights[i].coneFlags.z < 0.5f) continue;
        float3 L;
        float atten = 1.0f;
        if (lights[i].posDir.w < 0.5f) {
            L = normalize(lights[i].posDir.xyz);
        } else {
            float3 toLight = lights[i].posDir.xyz - input.worldPos;
            float dist = length(toLight);
            L = toLight / max(dist, 1e-5f);
            float range = lights[i].spotRange.w;
            if (range > 0.0f) {
                float ratio = saturate(1.0f - dist / range);
                atten = ratio * ratio;
            }
            if (lights[i].posDir.w > 1.5f) {
                float theta = dot(-L, normalize(lights[i].spotRange.xyz));
                float eps = max(lights[i].coneFlags.x - lights[i].coneFlags.y, 1e-4f);
                atten *= saturate((theta - lights[i].coneFlags.y) / eps);
            }
        }
        float NdotL = max(dot(N, L), 0.0f);
        if (NdotL <= 0.0f) continue;
        float shadow = (i == 0 && lights[i].posDir.w < 0.5f) ? EvalShadow(input.worldPos, NdotL) : 1.0f;
        float3 radiance = lights[i].colorInt.xyz * lights[i].colorInt.w * atten * shadow;

        if (pbrParams.z > 1.5f) {
            float3 H = normalize(V + L);
            float D = DistGGX(max(dot(N, H), 0.0f), roughness);
            float G = GeomSchlick(NdotV, roughness) * GeomSchlick(NdotL, roughness);
            float3 F = F0 + (1.0f - F0) * pow(saturate(1.0f - max(dot(H, V), 0.0f)), 5.0f);
            float3 spec = (D * G * F) / max(4.0f * NdotV * NdotL, 1e-4f);
            float3 kD = (1.0f - F) * (1.0f - metallic);
            total += (kD * albedo / PI + spec) * radiance * NdotL;
        } else {
            total += albedo * radiance * NdotL;
        }
    }

    float3 rgb = total + emissiveBlend.xyz;
    rgb = saturate(rgb / (rgb + 1.0f) * 1.15f);
    return float4(rgb * alpha, alpha);
}

// Depth-only directional shadow pass: MeshVS / MeshInstancedVS run with viewProjection set to the light's
// view-projection; this pixel shader only honours the section planes so cut-away geometry casts no shadow.
void ShadowPS(MeshPSIn input) {
    int clipCount = (int)(counts.x + 0.5f);
    [unroll]
    for (int c = 0; c < 6; c++) {
        if (c < clipCount && dot(clipPlanes[c].xyz, input.worldPos) + clipPlanes[c].w < 0.0f)
            discard;
    }
}

LinePointPSIn LinePointVS(LinePointVSIn v) {
    LinePointPSIn o;
    float4 wp = mul(float4(v.position, 1.0f), world);
    o.worldPos = wp.xyz;
    o.position = mul(wp, viewProjection);
    o.color = v.color;
    return o;
}

float4 LinePointPS(LinePointPSIn input) : SV_TARGET {
    int clipCount = (int)(counts.x + 0.5f);
    [unroll]
    for (int c = 0; c < 6; c++) {
        if (c < clipCount && dot(clipPlanes[c].xyz, input.worldPos) + clipPlanes[c].w < 0.0f)
            discard;
    }
    float a = saturate(input.color.a);
    return float4(input.color.rgb * a, a);
}
