namespace MicroSugar.Mxui.Rendering.Shaders;

public enum ShaderStage { Vertex, Fragment }

/// <summary>Versioned, static shader ABI. Runtime never parses authoring manifests, reflects
/// shader bindings, downloads tools or compiles source. D3D11 is the first offline target.</summary>
public static class VertexColorShaders
{
    public const string ProgramId = "Mxui.VertexColor";
    public const int AbiVersion = 1;
    public const int PositionOffset = 0;
    public const int ColorOffset = 12;
    public const int VertexStride = 28;
    public const int TransformBinding = 0;
    public const int TransformBytes = 64;
    // System.Numerics row-vector transform, row-major bytes; depth is 0..1.
    // GL targets must adapt clip Z once, not transpose and remap twice.
    public static Stream OpenDirect3D11Bytecode(ShaderStage stage)
    {
        var name = stage switch
        {
            ShaderStage.Vertex => "Mxui.VertexColor.D3D11.Vertex",
            ShaderStage.Fragment => "Mxui.VertexColor.D3D11.Fragment",
            _ => throw new ArgumentOutOfRangeException(nameof(stage))
        };
        return typeof(VertexColorShaders).Assembly.GetManifestResourceStream(name) ??
            throw new InvalidOperationException("Missing offline shader artifact: " + name);
    }
}
