using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace MicroSugar.Mxui.LanguageServer;

public sealed class SourceNavigation
{
    public CSharpModel Model { get; } = new();
    private readonly Dictionary<string, List<(string Path, JsonObject Range, string? Hash, string? WorkspacePath)>> _symbols = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _bases = new(StringComparer.Ordinal);
    private long _bytes;
    public SourceNavigation(IEnumerable<string>? files = null, IEnumerable<string>? workspaceRoots = null)
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "framework-source-index.json");
        if (File.Exists(bundled)) Read(bundled, null);
        foreach (var file in files ?? []) Read(file, workspaceRoots?.FirstOrDefault(root => Inside(root, file)));
    }
    private void Read(string file, string? boundary)
    {
        try { ReadCore(file, boundary); }
        catch (Exception error) when (error is NullReferenceException or InvalidOperationException or ArgumentException)
        { throw new FormatException("Invalid source index: " + file, error); }
    }
    private void ReadCore(string file, string? boundary)
    {
        var length = new FileInfo(file).Length;
        _bytes += length;
        if (length > 16 * 1024 * 1024 || _bytes > 32 * 1024 * 1024) throw new FormatException("Source indexes exceed the 16 MiB per-file / 32 MiB aggregate budget.");
        var index = JsonNode.Parse(File.ReadAllText(file))?.AsObject() ?? throw new FormatException("Invalid source index.");
        if (index["version"]?.GetValue<int>() != 1 || index["symbols"] is not JsonObject symbols || index["files"] is not JsonObject hashes)
            throw new FormatException("Invalid source index contract.");
        var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, index["root"]!.GetValue<string>()));
        var workspacePath = index["workspacePath"]?.GetValue<string>();
        if (boundary is not null && (!Inside(boundary, root) || Linked(boundary, root))) throw new FormatException("Source root must remain inside its workspace.");
        foreach (var symbol in symbols)
        {
            if (symbol.Value is not JsonArray declarations) throw new FormatException("Invalid source declarations.");
            foreach (var entry in declarations)
            {
                if (entry is not JsonObject item || item["file"] is not JsonValue source || !source.TryGetValue<string>(out var relative) ||
                    item["range"] is not JsonObject range) throw new FormatException("Invalid source location.");
                Model.Add(symbol.Key, item);
                var path = Path.GetFullPath(Path.Combine(root, relative));
                if (!Inside(root, path) || boundary is not null && Linked(boundary, path)) throw new FormatException("Source path escapes its root.");
                var start = Position.Read(range["start"]!); var end = Position.Read(range["end"]!);
                if (start.Line < 0 || start.Character < 0 || end.Line < start.Line || end.Character < 0 || end.Line == start.Line && end.Character < start.Character)
                    throw new FormatException("Invalid source range.");
                if (!_symbols.TryGetValue(symbol.Key, out var locations)) _symbols[symbol.Key] = locations = [];
                locations.Add((path, (JsonObject)range.DeepClone(), hashes[relative]?.GetValue<string>(), workspacePath is null ? null : Path.Combine(workspacePath, relative)));
                foreach (var parent in item["bases"] as JsonArray ?? [])
                {
                    if (!_bases.TryGetValue(symbol.Key, out var parents)) _bases[symbol.Key] = parents = new(StringComparer.Ordinal);
                    var name = parent!.GetValue<string>(); var generic = name.IndexOf('<'); if (generic >= 0) name = name[..generic]; parents.Add(name.Replace("global::", "", StringComparison.Ordinal));
                }
            }
        }
    }
    public JsonArray Find(string identity, IEnumerable<string> roots)
    {
        identity = identity.Replace("global::", "", StringComparison.Ordinal);
        var result = new JsonArray(); var visited = new HashSet<string>(StringComparer.Ordinal);
        FindCore(identity);
        return result;
        void FindCore(string id)
        {
            if (!visited.Add(id) || visited.Count > 128) return;
            if (_symbols.TryGetValue(id, out var locations))
            {
                foreach (var location in locations)
                {
                    var target = location.Path;
                    if (location.WorkspacePath is { } local && location.Hash is { } hash)
                        foreach (var root in roots)
                        {
                            var candidate = Path.GetFullPath(Path.Combine(root, local));
                            if (Inside(root, candidate) && !Linked(root, candidate) && File.Exists(candidate) && new FileInfo(candidate).Length <= 3 * TextDocument.MaximumLength &&
                                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(candidate))) == hash) { target = candidate; break; }
                        }
                    if (File.Exists(target)) result.Add(Json.Object("uri", new Uri(target).AbsoluteUri, "range", location.Range.DeepClone()));
                }
                return;
            }
            var dot = id.LastIndexOf('.'); if (dot < 0) return;
            var owner = id[..dot]; var member = id[dot..];
            if (!_bases.TryGetValue(owner, out var parents)) return;
            foreach (var parent in parents)
            {
                var ns = owner.LastIndexOf('.') is var separator && separator >= 0 ? owner[..separator] + "." : "";
                var resolved = _symbols.ContainsKey(parent) ? parent : _symbols.ContainsKey(ns + parent) ? ns + parent :
                    _bases.Keys.SingleOrDefaultSafe(k => k.EndsWith("." + parent, StringComparison.Ordinal));
                if (resolved is not null) FindCore(resolved + member);
            }
        }
    }
    private static bool Inside(string root, string path) => Path.GetRelativePath(root, path) is var relative && !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    private static bool Linked(string root, string file)
    {
        for (var path = file; path != root && !string.IsNullOrEmpty(path); path = Path.GetDirectoryName(path)!)
            if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return true;
        return false;
    }
}
internal static class SourceEnumerable
{
    internal static T? SingleOrDefaultSafe<T>(this IEnumerable<T> source, Func<T, bool> predicate) where T : class
    { var matches = source.Where(predicate).Take(2).ToArray(); return matches.Length == 1 ? matches[0] : null; }
}
