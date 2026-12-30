using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using TerraFX.Interop.DirectX;

namespace MicroSugar.Mxui.Rendering.Direct3D11;

[System.Runtime.Versioning.SupportedOSPlatform("windows10.0")]
internal sealed unsafe class D2DShaderProgram(byte[] bytecode)
{
    internal static readonly DrawingImage Transparent = DrawingImage.FromRgba32(1, 1, new byte[4]);
    internal readonly Guid Id = Guid.NewGuid();
    internal readonly byte[] Code = bytecode;
    private static readonly ConcurrentDictionary<(string?, int, string?), Lazy<D2DShaderProgram?>> Programs = new();

    internal static D2DShaderProgram? Get(DrawingShaderEffect effect)
    {
        var shader = effect.Shader;
        shader.Sources.TryGetValue("HLSL", out var source);
        return Programs.GetOrAdd((source, effect.Images.Length + 1, source == null ? shader.Name : null),
            static (key, name) => new(() => Compile(key.Item1, key.Item2, name)), shader.Name).Value;
    }

    // Provide the generated HLSL subset of the effect helper ABI without a Windows SDK on the client.
    private static string Helpers(int count)
    {
        var text = new StringBuilder("""
            static float4 mxScene;
            float4 D2DGetScenePosition() { return mxScene; }
            #define D2DSampleInputAtPosition(i,p) mxTexture##i.Sample(mxSampler##i,mxCoord##i.xy+((p)-mxScene.xy)*mxCoord##i.zw)
            #define D2D_PS_ENTRY(name) float4 mxBody()
            float4 mxBody();

            """);
        for (int i = 0; i < count; i++)
            text.AppendLine($"Texture2D mxTexture{i}:register(t{i}); SamplerState mxSampler{i}:register(s{i}); static float4 mxCoord{i};");
        text.Append("float4 Effect(float4 position:SV_POSITION,float4 scene:SCENE_POSITION");
        for (int i = 0; i < count; i++) text.Append($",float4 coord{i}:TEXCOORD{i}");
        text.Append("):SV_TARGET { mxScene=scene;");
        for (int i = 0; i < count; i++) text.Append($"mxCoord{i}=coord{i};");
        return text.AppendLine("return mxBody(); }").ToString();
    }

    private static D2DShaderProgram? Compile(string? source, int count, string name)
    {
        if (source == null) return Fail("MissingVariant", $"{name}: no HLSL variant. Drawing original content.");
        using var timing = RenderPerformanceDiagnostics.Begin("Effects.Shader.Compile", name);
        var bytes = Encoding.UTF8.GetBytes(source.Replace("#include \"d2d1effecthelpers.hlsli\"", Helpers(count)));
        ID3DBlob* code = null;
        ID3DBlob* errors = null;
        try
        {
            fixed (byte* input = bytes, entry = "Effect"u8, profile = "ps_4_0"u8)
            {
                int hr = D3DCompile(input, (nuint)bytes.Length, null, null, null, entry, profile, SkipOptimization, 0, &code, &errors);
                if (hr < 0)
                {
                    string? detail = errors == null ? null : Marshal.PtrToStringUTF8((nint)errors->GetBufferPointer());
                    return Fail("CompileFailed", $"HLSL {name} ({hr:X8}): {detail}");
                }
                return new(new ReadOnlySpan<byte>(code->GetBufferPointer(), checked((int)code->GetBufferSize())).ToArray());
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return Fail("CompileFailed", $"HLSL {name}: {ex.Message}");
        }
        finally
        {
            if (code != null) code->Release();
            if (errors != null) errors->Release();
        }
    }

    private static D2DShaderProgram? Fail(string reason, string detail)
    {
        System.Diagnostics.Trace.TraceWarning(detail);
        RenderPerformanceDiagnostics.Count("Effects.Shader." + reason, detail);
        return null;
    }

    private const uint SkipOptimization = 1u << 2;

    [DllImport("d3dcompiler_47.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int D3DCompile(byte* data, nuint length, void* name, void* macros, void* include,
        byte* entry, byte* profile, uint flags, uint flags2, ID3DBlob** code, ID3DBlob** errors);
}
