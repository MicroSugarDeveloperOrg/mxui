cbuffer MeshUniforms : register(b0) {
    row_major float4x4 transform;
    row_major float4x4 normalTransform;
    float4 tint;
    float4 light;
    float4 parameters;
};
Texture2D image : register(t0);
SamplerState filtering : register(s0);
struct MeshVertex { float3 position : POSITION; float3 normal : NORMAL; float4 color : COLOR; float2 uv : TEXCOORD; };
struct MeshOutput { float4 position : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD; };
MeshOutput VSMain(MeshVertex v) {
    MeshOutput o; o.position = mul(float4(v.position, 1.0), transform);
    float3 n = mul(float4(v.normal, 0.0), normalTransform).xyz;
    float d = length(n) > 0.0 ? max(dot(normalize(n), light.xyz), 0.0) : 0.0;
    o.color = v.color * tint * float4((parameters.x + (1.0 - parameters.x) * d * light.w).xxx, 1.0);
    o.uv = v.uv; return o;
}
float4 PSMain(MeshOutput v) : SV_TARGET {
    float4 c = image.Sample(filtering, v.uv) * v.color;
    if (c.a < parameters.y) discard;
    float alpha = parameters.z > 0.5 ? saturate(c.a) : 1.0;
    return float4(c.rgb * alpha, alpha);
}
