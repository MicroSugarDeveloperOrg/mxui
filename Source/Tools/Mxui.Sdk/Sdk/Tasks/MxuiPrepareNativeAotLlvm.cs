using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public sealed class MxuiPrepareNativeAotLlvm : Task
{
    [Required] public string NativeDirectory { get; set; }
    [Required] public string WebRoot { get; set; }
    [Required] public string AssemblyName { get; set; }
    [Required] public string CompilerVersion { get; set; }
    public string CoreLibSha256 { get; set; }
    public override bool Execute()
    {
        try
        {
            var files = new[] { "dotnet.js", "dotnet.runtime.js", "dotnet.native.js", "dotnet.native.wasm" };
            foreach (var file in files)
                if (!File.Exists(Path.Combine(NativeDirectory, file)))
                    throw new FileNotFoundException("NativeAOT-LLVM did not produce a required runtime artifact.", file);
            var framework = Path.Combine(WebRoot, "_framework");
            var destination = Path.Combine(framework, "native");
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.EnumerateFiles(NativeDirectory, "dotnet.*")
                .Where(file => file.EndsWith(".js", StringComparison.Ordinal) || file.EndsWith(".wasm", StringComparison.Ordinal) || file.EndsWith(".map", StringComparison.Ordinal)))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
            var boot = "import { dotnet as runtime } from './native/dotnet.js';\n" +
                "const asset = (name, hash) => ({ name, hash, resolvedUrl: new URL('./native/' + name, import.meta.url).href });\n" +
                "export const dotnet = runtime.withConfig({ mainAssemblyName: " + Quote(AssemblyName) +
                ", debugLevel: 0, environmentVariables: {}, resources: {\n" +
                "jsModuleNative: [asset('dotnet.native.js', " + Quote(Hash(Path.Combine(destination, "dotnet.native.js"))) + ")],\n" +
                "jsModuleRuntime: [asset('dotnet.runtime.js', " + Quote(Hash(Path.Combine(destination, "dotnet.runtime.js"))) + ")],\n" +
                "wasmNative: [asset('dotnet.native.wasm', " + Quote(Hash(Path.Combine(destination, "dotnet.native.wasm"))) + ")]\n" +
                "} });\nexport const mxuiCompilation = 'NativeAotLlvm';\n";
            WriteChanged(Path.Combine(framework, "dotnet.js"), boot);
            WriteChanged(Path.Combine(WebRoot, "mxui-compilation.json"),
                "{\"compilation\":\"NativeAotLlvm\",\"compilerVersion\":" + Quote(CompilerVersion) +
                ",\"mainAssembly\":" + Quote(AssemblyName) + ",\"hotReload\":false,\"customCoreLib\":" +
                (string.IsNullOrEmpty(CoreLibSha256) ? "false" : "true,\"coreLibSha256\":" + Quote(CoreLibSha256)) + "}\n");
            Log.LogMessage(MessageImportance.High, "Mxui NativeAOT-LLVM web root: {0}", Path.GetFullPath(WebRoot));
            return true;
        }
        catch (Exception error) { Log.LogError("MXUISDK032: NativeAOT-LLVM boot preparation failed: {0}", error.Message); return false; }
    }
    private static string Hash(string path)
    {
        using (var sha = SHA256.Create()) using (var input = File.OpenRead(path))
            return "sha256-" + Convert.ToBase64String(sha.ComputeHash(input));
    }
    private static string Quote(string value)
    {
        var result = new StringBuilder("\"");
        foreach (var character in value)
            if (character == '\\' || character == '"') result.Append('\\').Append(character);
            else if (character < 32 || character == '\u2028' || character == '\u2029') result.Append("\\u").Append(((int)character).ToString("x4"));
            else result.Append(character);
        return result.Append('"').ToString();
    }
    private static void WriteChanged(string path, string text)
    {
        if (!File.Exists(path) || File.ReadAllText(path) != text) File.WriteAllText(path, text, new UTF8Encoding(false));
    }
}
