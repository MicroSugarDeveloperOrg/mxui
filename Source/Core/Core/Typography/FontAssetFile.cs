using System.IO;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Typography;

/// <summary>Private, bounded temporary font file for native loaders that cannot consume a stream.</summary>
public sealed class FontAssetFile
{
    private static readonly ConditionalWeakTable<FontAsset, FontAssetFile> files = new();
    private static readonly HashSet<string> paths = new(StringComparer.Ordinal);
    static FontAssetFile()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            string[] owned;
            lock (paths) owned = paths.ToArray();
            foreach (var path in owned) Delete(path);
        };
    }
    public string Path { get; }
    private FontAssetFile(FontAsset asset)
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mxui-font-" + Guid.NewGuid().ToString("N") + ".ttf");
        try
        {
            using var file = new FileStream(Path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            using var source = asset.OpenRead(); source.CopyTo(file);
            lock (paths) paths.Add(Path);
        }
        catch { TryDelete(); throw; }
    }
    public static FontAssetFile For(FontAsset asset)
        => files.GetValue(asset ?? throw new ArgumentNullException(nameof(asset)), static value => new FontAssetFile(value));
    ~FontAssetFile() => TryDelete();
    private void TryDelete() => Delete(Path);
    private static void Delete(string path)
    {
        try { File.Delete(path); lock (paths) paths.Remove(path); }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
