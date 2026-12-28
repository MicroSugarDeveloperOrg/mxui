using System.Security.Cryptography;

namespace MicroSugar.Mxui.HotReload.Watch;

/// <summary>Content snapshots suppress duplicate Changed/Renamed events and timestamp-only saves.</summary>
public sealed class MarkupInputSnapshot
{
    private readonly Dictionary<string, string?> hashes;
    private MarkupInputSnapshot(Dictionary<string, string?> hashes) => this.hashes = hashes;
    public static MarkupInputSnapshot Read(IEnumerable<string> paths)
    {
        var hashes = new Dictionary<string, string?>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var path in paths)
        {
            try { hashes[path] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))); }
            catch (FileNotFoundException) { hashes[path] = null; }
            catch (DirectoryNotFoundException) { hashes[path] = null; }
        }
        return new(hashes);
    }
    public string[] ChangesSince(MarkupInputSnapshot previous)
        => hashes.Where(entry => !previous.hashes.TryGetValue(entry.Key, out var hash) || hash != entry.Value)
            .Select(entry => entry.Key).ToArray();
}
