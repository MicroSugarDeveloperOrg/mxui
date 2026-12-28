using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MicroSugar.Mxui.Tools.Shaders;

/// <summary>Build-time only. Version 1 supports offline HLSL/DXBC targets, not arbitrary
/// HLSL-to-Metal/GL translation. Paths stay inside the authoring package.</summary>
public static class ShaderPackageCompiler
{
    public static bool Process(string manifestPath, string? compiler = null)
    {
        if (Path.GetFileName(manifestPath) == "BasicMesh.mxshader.json") return BasicMeshPackageCompiler.Process(manifestPath, compiler);
        manifestPath = Path.GetFullPath(manifestPath);
        var directory = Path.GetDirectoryName(manifestPath)!;
        var manifestBytes = File.ReadAllBytes(manifestPath);
        using var document = JsonDocument.Parse(manifestBytes);
        var root = document.RootElement;
        if (root.GetProperty("schemaVersion").GetInt32() != 1 || root.GetProperty("program").GetString() != "Mxui.VertexColor" ||
            root.GetProperty("abiVersion").GetInt32() != 1 || root.GetProperty("vertexStride").GetInt32() != 28)
            throw new InvalidDataException("Unsupported shader ABI; update the static runtime bindings before compiling.");
        var attributes = root.GetProperty("attributes").EnumerateArray().ToArray();
        if (attributes.Length != 2 || attributes[0].GetProperty("semantic").GetString() != "POSITION" ||
            attributes[0].GetProperty("format").GetString() != "float3" || attributes[0].GetProperty("offset").GetInt32() != 0 ||
            attributes[1].GetProperty("semantic").GetString() != "COLOR" || attributes[1].GetProperty("format").GetString() != "float4" ||
            attributes[1].GetProperty("offset").GetInt32() != 12)
            throw new InvalidDataException("Vertex attributes differ from ABI v1.");
        var transform = root.GetProperty("transform");
        if (transform.GetProperty("binding").GetInt32() != 0 || transform.GetProperty("bytes").GetInt32() != 64 ||
            transform.GetProperty("matrix").GetString() != "row-major-row-vector" || transform.GetProperty("clipDepth").GetString() != "zero-to-one")
            throw new InvalidDataException("Transform binding differs from ABI v1.");
        var targets = root.GetProperty("targets").EnumerateArray().ToArray();
        if (targets.Length != 2) throw new InvalidDataException("Both vertex and fragment targets are required.");
        var outputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stages = new HashSet<string>(StringComparer.Ordinal);
        var records = new List<Artifact>();
        using var fingerprint = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        fingerprint.AppendData(Encoding.UTF8.GetBytes("Mxui.Shader.Compiler v1 /Ges /WX"));
        fingerprint.AppendData(NormalizeText(manifestPath));
        foreach (var target in targets)
        {
            var stage = target.GetProperty("stage").GetString()!;
            var profile = target.GetProperty("profile").GetString()!;
            var entry = target.GetProperty("entry").GetString()!;
            if (target.GetProperty("backend").GetString() != "Direct3D11" ||
                !(stage == "Vertex" && profile == "vs_4_0" && entry == "VS" || stage == "Fragment" && profile == "ps_4_0" && entry == "PS") || !stages.Add(stage))
                throw new InvalidDataException("Unsupported or duplicate offline shader target.");
            var source = Resolve(directory, target.GetProperty("source").GetString()!);
            var output = Resolve(directory, target.GetProperty("output").GetString()!);
            var expectedOutput = stage == "Vertex" ? "Vertex.cso" : "Fragment.cso";
            if (Path.GetFileName(output) != expectedOutput || !outputs.Add(output) || output.Equals(source, StringComparison.OrdinalIgnoreCase) || output.Equals(manifestPath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Shader outputs must be distinct artifacts.");
            var sourceBytes = NormalizeText(source);
            if (System.Text.RegularExpressions.Regex.IsMatch(Encoding.UTF8.GetString(sourceBytes), @"(?m)^\s*#\s*include\b"))
                throw new InvalidDataException("Shader includes need dependency tracking and are not supported by package schema v1.");
            fingerprint.AppendData(sourceBytes);
            records.Add(new(stage, profile, entry, source, output));
        }
        var inputHash = Convert.ToHexString(fingerprint.GetHashAndReset());
        var recordPath = Path.Combine(directory, "VertexColor.build.json");
        var verified = Verify(recordPath, inputHash, records);
        if (verified) return false;
        if (compiler is null) throw new InvalidDataException("Offline shader artifacts are missing or stale. Run --compile with Windows SDK fxc.exe.");
        compiler = Path.GetFullPath(compiler);
        if (!File.Exists(compiler)) throw new FileNotFoundException("Offline shader compiler not found.", compiler);
        // Compile all stages to temporary artifacts; a failed invocation cannot overwrite the old package.
        var temporary = new List<string>();
        try
        {
            foreach (var artifact in records)
            {
                var temp = artifact.Output + "." + Guid.NewGuid().ToString("N") + ".tmp"; temporary.Add(temp);
                var start = new ProcessStartInfo(compiler) { UseShellExecute = false, CreateNoWindow = true };
                foreach (var argument in new[] { "/nologo", "/Ges", "/WX", "/T", artifact.Profile, "/E", artifact.Entry, "/Fo", temp, artifact.Source }) start.ArgumentList.Add(argument);
                using var process = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException("Cannot start offline shader compiler.");
                process.WaitForExit();
                if (process.ExitCode != 0) throw new InvalidOperationException($"Shader compilation failed: {artifact.Stage} ({process.ExitCode}).");
                ValidateDxbc(temp);
            }
            for (var i = 0; i < records.Count; i++) File.Move(temporary[i], records[i].Output, true);
            var stamp = new BuildStamp(inputHash, records.Select(a => new OutputStamp(Path.GetFileName(a.Output), Hash(a.Output))).ToArray());
            File.WriteAllText(recordPath, JsonSerializer.Serialize(stamp, new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));
            return true;
        }
        finally { foreach (var temp in temporary) if (File.Exists(temp)) File.Delete(temp); }
    }
    private static string Resolve(string directory, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.IndexOfAny(['/', '\\']) >= 0 || relative is "." or "..")
            throw new InvalidDataException("Shader paths must be filenames within the package directory.");
        return Path.Combine(directory, relative);
    }
    private static bool Verify(string record, string inputHash, List<Artifact> artifacts)
    {
        if (!File.Exists(record)) return false;
        try
        {
            using var stamp = JsonDocument.Parse(File.ReadAllBytes(record));
            if (stamp.RootElement.GetProperty("InputHash").GetString() != inputHash) return false;
            var outputs = stamp.RootElement.GetProperty("Outputs").EnumerateArray().ToArray();
            if (outputs.Length != artifacts.Count) return false;
            for (var i = 0; i < outputs.Length; i++)
            {
                if (!File.Exists(artifacts[i].Output) || outputs[i].GetProperty("File").GetString() != Path.GetFileName(artifacts[i].Output) ||
                    outputs[i].GetProperty("Hash").GetString() != Hash(artifacts[i].Output)) return false;
                ValidateDxbc(artifacts[i].Output);
            }
            return true;
        }
        catch (Exception error) when (error is JsonException or InvalidDataException or KeyNotFoundException) { return false; }
    }
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    private static byte[] NormalizeText(string path) => Encoding.UTF8.GetBytes(File.ReadAllText(path).Replace("\r\n", "\n").Replace("\r", "\n"));
    private static void ValidateDxbc(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 32 || !bytes.AsSpan(0, 4).SequenceEqual("DXBC"u8)) throw new InvalidDataException("Expected offline DXBC bytecode.");
    }
    private sealed record Artifact(string Stage, string Profile, string Entry, string Source, string Output);
    private sealed record OutputStamp(string File, string Hash);
    private sealed record BuildStamp(string InputHash, OutputStamp[] Outputs);
}
