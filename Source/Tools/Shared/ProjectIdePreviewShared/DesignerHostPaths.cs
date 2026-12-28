using System.Text.Json.Nodes;
namespace MicroSugar.Mxui.Tools.Preview;
// Tool process selection only: no application or platform assemblies are loaded in the language server.
internal static class DesignerHostPaths
{
    internal static string Resolve(string directory)
    {
        var configured = Environment.GetEnvironmentVariable("MXUI_DESIGNER_PATH");
        string file;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (!Path.IsPathFullyQualified(configured)) throw new ArgumentException("MXUI_DESIGNER_PATH must be absolute.");
            file = configured;
            if (file.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) file = Path.Combine(file, "Contents/MacOS/Mxui.Designer.macOS");
        }
        else
        {
            var platform = OperatingSystem.IsWindows() ? "win32" : OperatingSystem.IsLinux() ? "linux" : OperatingSystem.IsMacOS() ? "darwin" : throw new PlatformNotSupportedException("No native designer host for this OS.");
            var manifest = Path.Combine(directory, "designer-hosts.json");
            if (!File.Exists(manifest)) throw new FileNotFoundException("Native designer manifest is missing; rebuild the IDE package.", manifest);
            var mapping = JsonNode.Parse(File.ReadAllText(manifest));
            if(mapping?["version"]?.GetValue<int>()!=1)throw new FormatException("Unsupported native designer manifest version.");
            var relative = mapping?["hosts"]?[platform]?.GetValue<string>() ?? throw new FormatException("Missing native designer platform mapping.");
            file = Path.GetFullPath(Path.Combine(directory, relative));
            if (!DesignDocumentContext.Inside(Path.GetFullPath(directory), file)) throw new FormatException("Designer host escapes its payload.");
        }
        if (!File.Exists(file)) throw new FileNotFoundException("Build/package the native designer host on this platform, or configure mxui.designerPath / MXUI_DESIGNER_PATH.", file);
        return file;
    }
}
