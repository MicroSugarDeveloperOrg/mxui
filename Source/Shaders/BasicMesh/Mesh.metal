#include <metal_stdlib>
using namespace metal;
struct MeshVertex { packed_float3 position; packed_float3 normal; packed_float4 color; packed_float2 uv; };
struct MeshUniforms { float4x4 transform; float4x4 normalTransform; float4 tint; float4 light; float4 parameters; };
struct MeshOutput { float4 position [[position]]; float4 color; float2 uv; };
vertex MeshOutput meshVertex(const device MeshVertex* vertices [[buffer(0)]], constant MeshUniforms& u [[buffer(1)]], uint id [[vertex_id]]) {
    MeshVertex v = vertices[id]; MeshOutput o;
    o.position = u.transform * float4(v.position, 1.0);
    float3 n = float3x3(u.normalTransform[0].xyz, u.normalTransform[1].xyz, u.normalTransform[2].xyz) * float3(v.normal);
    float d = length(n) > 0.0 ? max(dot(normalize(n), u.light.xyz), 0.0) : 0.0;
    o.color = float4(v.color) * u.tint * float4(float3(u.parameters.x + (1.0 - u.parameters.x) * d * u.light.w), 1.0);
    o.uv = v.uv; return o;
}
fragment float4 meshFragment(MeshOutput v [[stage_in]], constant MeshUniforms& u [[buffer(1)]], texture2d<float> image [[texture(0)]], sampler filtering [[sampler(0)]]) {
    float4 c = image.sample(filtering, v.uv) * v.color;
    if (c.a < u.parameters.y) discard_fragment();
    float alpha = u.parameters.z > 0.5 ? clamp(c.a, 0.0, 1.0) : 1.0;
    return float4(c.rgb * alpha, alpha);
}
