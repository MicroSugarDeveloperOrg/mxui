using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-only source assets. Nothing in this index is needed by the runtime.</summary>
public sealed class MxuiResourceAssets
{
    private sealed record Index(int Version, string Assembly, Dictionary<string, string> Assets);
    private static readonly AsyncLocal<MxuiResourceAssets?> Current = new();
    private readonly Dictionary<string, string> uris = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> sources = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    private readonly List<string> roots = new();

    public static void Export(string assembly, string root, string output, IEnumerable<string> files)
    {
        ValidateAssembly(assembly);
        root = Path.GetFullPath(root);
        var assets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in files.OrderBy(p => p, StringComparer.Ordinal))
        {
            var full = Path.GetFullPath(file);
            var name = Normalize(Path.GetRelativePath(root, full).Replace('\\', '/'));
            if (!assets.TryAdd(name, File.ReadAllText(full))) throw new FormatException("Duplicate asset: " + name);
        }
        var json = JsonSerializer.Serialize(new Index(1, assembly, assets));
        output = Path.GetFullPath(output);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        if (!File.Exists(output) || File.ReadAllText(output) != json) File.WriteAllText(output, json);
    }

    public MxuiResourceAssets(IEnumerable<string> indexes)
    {
        var assemblies = new HashSet<string>(StringComparer.Ordinal);
        foreach (var indexPath in indexes)
        {
            var path = Path.GetFullPath(indexPath);
            var index = JsonSerializer.Deserialize<Index>(File.ReadAllText(path)) ?? throw new FormatException("Empty resource index: " + path);
            if (index.Version != 1 || index.Assets is null) throw new FormatException("Unsupported resource index: " + path);
            ValidateAssembly(index.Assembly);
            if (!assemblies.Add(index.Assembly)) throw new FormatException("Duplicate resource assembly: " + index.Assembly);
            var root = Path.Combine(Path.GetDirectoryName(path)!, ".mxuiassets", index.Assembly);
            roots.Add(root + Path.DirectorySeparatorChar);
            foreach (var asset in index.Assets)
            {
                if (asset.Value is null) throw new FormatException("Null resource source: " + asset.Key);
                var name = Normalize(asset.Key);
                var virtualPath = Path.GetFullPath(Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar)));
                if (!uris.TryAdd("mxuires://" + index.Assembly + "/" + name, virtualPath) || !sources.TryAdd(virtualPath, asset.Value))
                    throw new FormatException("Duplicate resource asset: " + name);
            }
        }
    }

    public IDisposable Enter()
    {
        var previous = Current.Value;
        Current.Value = this;
        return new Scope(() => Current.Value = previous);
    }

    private static readonly AsyncLocal<List<string>?> Reads = new();
    internal static IDisposable TrackReads(List<string> inputs)
    {
        var previous = Reads.Value;
        Reads.Value = inputs;
        return new Scope(() => Reads.Value = previous);
    }

    public static string Read(string path)
    {
        path = Path.GetFullPath(path);
        Reads.Value?.Add(path);
        if (Current.Value is { } assets)
        {
            if (assets.sources.TryGetValue(path, out var source)) return source;
            if (assets.roots.Any(root => path.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)))
                throw new FormatException("Resource asset is not exported in its index: " + path);
        }
        return File.ReadAllText(path);
    }

    public static string Resolve(string source, string file, string rootFile)
    {
        if (string.IsNullOrWhiteSpace(source)) throw new FormatException("An include needs a nonempty source.");
        if (source.Contains("://", StringComparison.Ordinal))
        {
            const string prefix = "mxuires://";
            if (!source.StartsWith(prefix, StringComparison.Ordinal)) throw new FormatException("Unsupported resource URI: " + source);
            var slash = source.IndexOf('/', prefix.Length);
            if (slash < 0) throw new FormatException("Resource URI needs an assembly and asset path: " + source);
            var assembly = source[prefix.Length..slash];
            ValidateAssembly(assembly);
            var uri = prefix + assembly + "/" + Normalize(source[(slash + 1)..]);
            if (Current.Value is not { } assets || !assets.uris.TryGetValue(uri, out var path))
                throw new FormatException("Resource URI is not exported by a referenced MxuiResourceIndex: " + uri);
            return path;
        }
        var assetRoot = Current.Value?.roots.FirstOrDefault(root => Path.GetFullPath(file).StartsWith(root,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
        var directory = source.StartsWith('/') ? assetRoot ?? Path.GetDirectoryName(rootFile)! : Path.GetDirectoryName(file)!;
        var resolved = Path.GetFullPath(Path.Combine(directory, source.TrimStart('/', '\\')));
        if (assetRoot is not null && !resolved.StartsWith(assetRoot, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new FormatException("Resource include escapes its assembly: " + source);
        return resolved;
    }

    private static string Normalize(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Contains('\\') || name.Contains('%') || name.Contains('?') || name.Contains('#') ||
            name.Split('/').Any(part => part is "" or "." or ".." || part.Contains(':')) ||
            !(name.EndsWith(".mxaml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".mxcss", StringComparison.OrdinalIgnoreCase)))
            throw new FormatException("Invalid resource asset path: " + name);
        return name;
    }

    private static void ValidateAssembly(string assembly)
    {
        if (string.IsNullOrWhiteSpace(assembly) || assembly is "." or ".." || assembly.Any(c => !char.IsLetterOrDigit(c) && c is not '.' and not '_' and not '-'))
            throw new FormatException("Invalid resource assembly name: " + assembly);
    }

    private sealed class Scope(Action dispose) : IDisposable
    {
        private Action? cleanup = dispose;
        public void Dispose() => Interlocked.Exchange(ref cleanup, null)?.Invoke();
    }
}
