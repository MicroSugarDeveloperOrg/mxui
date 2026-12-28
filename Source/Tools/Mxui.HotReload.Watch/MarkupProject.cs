using System.Text.Json;

namespace MicroSugar.Mxui.HotReload.Watch;

// An evaluated project owns the file list and output metadata. Filesystem globs
// only wake it up; they never override Include/Remove, links or resource roles.
internal sealed class MarkupProject
{
    internal static readonly StringComparer Paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    internal HashSet<string> Inputs { get; } = new(Paths);
    internal HashSet<string> Outputs { get; } = new(Paths);
    internal HashSet<string> ExcludedDirectories { get; } = new(Paths);
    internal string Intermediate { get; }
    internal bool CanRefresh { get; }
    internal bool Fast { get; }
    internal MarkupProject(JsonElement json, string project)
    {
        var directory = Path.GetDirectoryName(project)!;
        var properties = json.GetProperty("Properties");
        string Get(string name) => properties.TryGetProperty(name, out var value) ? value.GetString() ?? "" : "";
        Intermediate = Path.GetFullPath(Get("IntermediateOutputPath"), directory);
        CanRefresh = Get("MxuiHotReloadRefreshSupported") == "true";
        Fast = Get("MxuiStyleCompilerBatching") == "true" && Get("_MxuiBuildRepositoryCompiler") == "true";
        foreach (var name in new[] { "BaseIntermediateOutputPath", "IntermediateOutputPath", "OutputPath" })
            if (Get(name) is { Length: > 0 } path)
            {
                var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path, directory));
                if (!Paths.Equals(full, directory)) ExcludedDirectories.Add(full);
            }
        foreach (var group in json.GetProperty("Items").EnumerateObject())
            foreach (var item in group.Value.EnumerateArray())
            {
                if (item.TryGetProperty("FullPath", out var path) && path.GetString() is { } file) Inputs.Add(Path.GetFullPath(file));
                foreach (var name in new[] { "PageCss", "Symbols" })
                    if (item.TryGetProperty(name, out var extra) && !string.IsNullOrWhiteSpace(extra.GetString()))
                        Inputs.Add(Path.GetFullPath(extra.GetString()!, directory));
                if (item.TryGetProperty("OutputFile", out var output) && !string.IsNullOrWhiteSpace(output.GetString()))
                    Outputs.Add(Path.GetFullPath(output.GetString()!, directory));
            }
    }
}
