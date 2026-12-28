using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace MicroSugar.Mxui.LanguageServer;

public static class SourceIndexExporter
{
    public static void Export(string directory, string output)
    {
        directory = Path.GetFullPath(directory); output = Path.GetFullPath(output);
        var sourceRoot = Path.Combine(Path.GetDirectoryName(output)!, "sources");
        var symbols = new JsonObject(); var files = new JsonObject();
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var file in Directory.EnumerateFiles(directory, "*.cs", options).Order(StringComparer.Ordinal))
        {
            var relative = Path.GetRelativePath(directory, file).Replace('\\', '/');
            if (relative.Split('/').Any(p => p is "bin" or "obj" or ".vs")) continue;
            var source = File.ReadAllText(file); if (source.Length > TextDocument.MaximumLength) continue;
            var declarations = CSharpModel.Read(source); if (declarations.Count == 0) continue;
            foreach (var pair in declarations)
            {
                if (symbols[pair.Key] is not JsonArray list) symbols[pair.Key] = list = new JsonArray();
                foreach (var declaration in pair.Value!.AsArray()) { var item = declaration!.DeepClone(); item["file"] = relative; list.Add(item); }
            }
            files[relative] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
            var target = Path.Combine(sourceRoot, relative.Replace('/', Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (!File.Exists(target) || File.ReadAllText(target) != source) File.Copy(file, target, true);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var isFramework = Path.GetFileName(directory) == "Core" && Path.GetFileName(Path.GetDirectoryName(directory)) == "Source";
        File.WriteAllText(output, Json.Object("version", 1, "root", "sources", "workspacePath", isFramework ? "Source/Core" : null, "files", files, "symbols", symbols).ToJsonString());
    }
}
