using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MicroSugar.Mxui.Tools.Shaders;
/// <summary>Static BasicMesh ABI with authored equivalent GLSL/MSL and offline DXBC.
/// No runtime compiler dependency and no general-purpose HLSL translation claim.</summary>
internal static class BasicMeshPackageCompiler
{
    private static readonly string[] Files = ["BasicMesh.mxshader.json", "Mesh.hlsl", "Vertex.glsl", "Fragment.glsl", "Mesh.metal", "Vertex.cso", "Fragment.cso", "WebGL2.js"];
    internal static bool Process(string manifest, string? compiler)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(manifest))!;
        using var doc = JsonDocument.Parse(File.ReadAllBytes(manifest));
        var r = doc.RootElement;
        if (r.GetProperty("schemaVersion").GetInt32() != 2 || r.GetProperty("program").GetString() != "Mxui.BasicMesh" || r.GetProperty("abiVersion").GetInt32() != 1 || r.GetProperty("vertexStride").GetInt32() != 48 || r.GetProperty("uniformBytes").GetInt32() != 176 || r.GetProperty("matrix").GetString() != "row-major-row-vector" || r.GetProperty("clipDepth").GetString() != "zero-to-one")
            throw new InvalidDataException("Unsupported BasicMesh ABI.");
        string[] semantics = ["POSITION", "NORMAL", "COLOR", "TEXCOORD"], formats = ["float3", "float3", "float4", "float2"];
        int[] offsets = [0, 12, 24, 40];
        var a = r.GetProperty("attributes").EnumerateArray().ToArray();
        if (a.Length != 4)
            throw new InvalidDataException("Invalid mesh attributes.");
        for (var i = 0; i < 4; i++)
            if (a[i].GetProperty("semantic").GetString() != semantics[i] || a[i].GetProperty("format").GetString() != formats[i] || a[i].GetProperty("offset").GetInt32() != offsets[i])
                throw new InvalidDataException("Invalid mesh attribute ABI.");
        foreach (var n in new[]
        {
            "textureBinding",
            "samplerBinding",
            "uniformBinding"
        }

        )
            if (r.GetProperty(n).GetInt32() != 0)
                throw new InvalidDataException("Invalid mesh resource binding.");
        if (!r.GetProperty("targets").EnumerateArray().Select(t => t.GetString()).SequenceEqual(new[] { "Direct3D11", "OpenGL150", "GLES300", "Metal", "WebGL2", "CanvasKit" }))
            throw new InvalidDataException("Invalid mesh target set.");
        var record = Path.Combine(directory, "BasicMesh.build.json");
        if (compiler is null)
        {
            var expected = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(record))!;
            if (expected.Count != Files.Length || Files.Any(f => !expected.TryGetValue(f, out var hash) || hash != Hash(Path.Combine(directory, f))))
                throw new InvalidDataException("BasicMesh shader artifacts are stale; compile the package.");
            VerifyBrowser(directory);
            return false;
        }

        foreach (var(profile, entry, file)in new[]
        {
            ("vs_4_0", "VSMain", "Vertex.cso"),
            ("ps_4_0", "PSMain", "Fragment.cso")
        }

        )
        {
            var temp = Path.Combine(directory, file + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                var info = new ProcessStartInfo(compiler)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                foreach (var argument in new[]
                {
                    "/nologo",
                    "/Ges",
                    "/WX",
                    "/T",
                    profile,
                    "/E",
                    entry,
                    "/Fo",
                    temp,
                    Path.Combine(directory, "Mesh.hlsl")
                }

                )
                    info.ArgumentList.Add(argument);
                using var p = System.Diagnostics.Process.Start(info) ?? throw new InvalidOperationException("Shader compiler did not start.");
                p.WaitForExit();
                if (p.ExitCode != 0)
                    throw new InvalidDataException("BasicMesh offline compilation failed.");
                File.Move(temp, Path.Combine(directory, file), true);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }

        // Browser artifact is mechanically derived from the same authored GLSL source.
        var browser = Path.Combine(directory, "WebGL2.js");
        var vertex = File.ReadAllText(Path.Combine(directory, "Vertex.glsl")).Replace("\r\n", "\n").Replace("#version 150", "#version 300 es\nprecision highp float;");
        var fragment = File.ReadAllText(Path.Combine(directory, "Fragment.glsl")).Replace("\r\n", "\n").Replace("#version 150", "#version 300 es\nprecision highp float;");
        File.WriteAllText(browser, "// Generated from Source/Shaders/BasicMesh; verified by the shader package tool.\nexport const vertex=" + JsonSerializer.Serialize(vertex) + ";\nexport const fragment=" + JsonSerializer.Serialize(fragment) + ";\n");
        var deployed = BrowserFile(directory);
        if (Directory.Exists(Path.GetDirectoryName(deployed)))
            File.Copy(browser, deployed, true);
        File.WriteAllText(record, JsonSerializer.Serialize(Files.ToDictionary(f => f, f => Hash(Path.Combine(directory, f))), new JsonSerializerOptions { WriteIndented = true }) + "\n");
        VerifyBrowser(directory);
        return true;
    }

    private static string BrowserFile(string directory) => Path.GetFullPath(Path.Combine(directory, "../../Bridges/Mxui.Wasm.Render/wwwroot/mesh-shaders.js"));
    private static void VerifyBrowser(string directory)
    {
        var s = File.ReadAllText(Path.Combine(directory, "WebGL2.js"));
        var deployed = BrowserFile(directory);
        if (File.Exists(deployed) && File.ReadAllText(deployed).Replace("\r\n", "\n") != s.Replace("\r\n", "\n"))
            throw new InvalidDataException("Stale deployed browser mesh shader.");
        foreach (var name in new[]
        {
            "Vertex",
            "Fragment"
        }

        )
        {
            var marker = "export const " + name.ToLowerInvariant() + "=";
            var start = s.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
            var end = s.IndexOf(";\n", start, StringComparison.Ordinal);
            if (end < 0)
                end = s.IndexOf(";\r\n", start, StringComparison.Ordinal);
            if (start < marker.Length || end < 0)
                throw new InvalidDataException("Missing browser mesh shader.");
            var source = JsonSerializer.Deserialize<string>(s[start..end]);
            var expected = File.ReadAllText(Path.Combine(directory, name + ".glsl")).Replace("\r\n", "\n").Replace("#version 150", "#version 300 es\nprecision highp float;");
            if (source != expected)
                throw new InvalidDataException("Stale browser mesh shader.");
        }
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(Path.GetExtension(path) == ".cso" ? File.ReadAllBytes(path) : Encoding.UTF8.GetBytes(File.ReadAllText(path).Replace("\r\n", "\n"))));
}
