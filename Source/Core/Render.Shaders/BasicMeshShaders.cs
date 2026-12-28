using System;
using System.IO;

namespace MicroSugar.Mxui.Rendering.Shaders;
/// <summary>Versioned, authored equivalent shader targets. No runtime HLSL translation.
/// Position/normal/color/UV offsets: 0/12/24/40. Matrices use row-vector authoring;
/// GL/MSL upload the same bytes as column matrices. Only GL converts clip depth.</summary>
public static class BasicMeshShaders
{
    public const int VertexStride = 48, UniformBytes = 176;
    public static string Vertex(bool es = false) => Source("Vertex").Replace("#version 150", es ? "#version 300 es\nprecision highp float;" : "#version 150");
    public static string Fragment(bool es = false) => Source("Fragment").Replace("#version 150", es ? "#version 300 es\nprecision highp float;" : "#version 150");
    public static string Metal => Source("Metal");
    public static byte[] Direct3DVertex => Bytes("D3D11.Vertex");
    public static byte[] Direct3DFragment => Bytes("D3D11.Fragment");

    private static string Source(string name)
    {
        using var s = Open(name);
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    private static byte[] Bytes(string name)
    {
        using var s = Open(name);
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    private static Stream Open(string name) => typeof(BasicMeshShaders).Assembly.GetManifestResourceStream("Mxui.BasicMesh." + name) ?? throw new InvalidOperationException("Missing BasicMesh shader asset: " + name);
}
