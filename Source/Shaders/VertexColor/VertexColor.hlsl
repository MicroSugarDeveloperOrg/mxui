// Mxui.VertexColor ABI v1: POSITION=float3 at 0, COLOR=float4 at 12, stride=28.
// b0: row-major 64-byte System.Numerics row-vector transform, depth 0..1.
cbuffer Camera : register(b0) { row_major float4x4 WorldViewProjection; };
struct Input { float3 Position : POSITION; float4 Color : COLOR; };
struct Output { float4 Position : SV_POSITION; float4 Color : COLOR; };
Output VS(Input input) { Output result; result.Position=mul(float4(input.Position,1),WorldViewProjection); result.Color=input.Color; return result; }
float4 PS(Output input) : SV_TARGET { return input.Color; }
