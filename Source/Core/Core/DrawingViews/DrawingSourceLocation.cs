using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Immutable build-time declaration span. Coordinates are zero-based UTF-16;
/// the digest is SHA-256 of UTF-8 source text without a BOM.</summary>
public sealed record DrawingSourceLocation
{
    public string Path { get; }
    public string ContentHash { get; }
    public int StartLine { get; }
    public int StartCharacter { get; }
    public int EndLine { get; }
    public int EndCharacter { get; }
    public string Kind { get; }
    public DrawingSourceLocation(string path, string contentHash, int startLine, int startCharacter,
        int endLine, int endCharacter, string kind = "element")
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 4096 || path.Any(char.IsControl)) throw new ArgumentException("A bounded source path is required.", nameof(path));
        if (contentHash is null || contentHash.Length != 64 || contentHash.Any(c => !Uri.IsHexDigit(c))) throw new ArgumentException("A SHA-256 source digest is required.", nameof(contentHash));
        if (startLine < 0 || startCharacter < 0 || endLine < startLine || endCharacter < 0 || endLine == startLine && endCharacter < startCharacter)
            throw new ArgumentOutOfRangeException(nameof(startLine));
        if (string.IsNullOrEmpty(kind) || kind.Length > 64) throw new ArgumentException("A bounded declaration kind is required.", nameof(kind));
        Path = path; ContentHash = contentHash; StartLine = startLine; StartCharacter = startCharacter;
        EndLine = endLine; EndCharacter = endCharacter; Kind = kind;
    }
}

/// <summary>Optional weak provenance. Generated calls are removed by the C# compiler unless
/// MXUI_SOURCE_MAPS is defined. No renderer, reflection scan or file access is involved.</summary>
public static class DrawingSourceMap
{
    private sealed class Entry
    {
        internal DrawingSourceLocation? Location;
        internal Dictionary<object, DrawingSourceLocation>? Resources;
    }
    private static readonly object Gate = new();
    private static ConditionalWeakTable<object, Entry>? _entries;
    // Repeated template instances share immutable declaration spans, never their
    // target objects. Include the digest so Hot Reload keeps each version exact.
    private const int DeclarationCapacity = 1024;
    private static Dictionary<int, List<DrawingSourceLocation>>? _declarations;
    private static int _declarationCount;
    private static DrawingSourceLocation Declaration(string path, string hash, int line, int column,
        int endLine, int endColumn, string kind)
    {
        // An integer bucket avoids large struct comparer copies/boxing in the
        // Wasm interpreter. Always compare every field, including on collisions.
        int key;
        unchecked
        {
            key = (path?.GetHashCode() ?? 0) * 397 ^ (hash?.GetHashCode() ?? 0);
            key = key * 397 ^ line; key = key * 397 ^ column;
            key = key * 397 ^ endLine; key = key * 397 ^ endColumn;
            key = key * 397 ^ (kind?.GetHashCode() ?? 0);
        }
        lock (Gate)
        {
            if (_declarations?.TryGetValue(key, out var existing) == true)
                foreach (var span in existing)
                    if (span.StartLine == line && span.StartCharacter == column && span.EndLine == endLine &&
                        span.EndCharacter == endColumn && string.Equals(span.Path, path, StringComparison.Ordinal) &&
                        string.Equals(span.ContentHash, hash, StringComparison.Ordinal) && string.Equals(span.Kind, kind, StringComparison.Ordinal))
                        return span;
            var location = new DrawingSourceLocation(path!, hash!, line, column, endLine, endColumn, kind!);
            _declarations ??= new();
            if (_declarationCount >= DeclarationCapacity) { _declarations.Clear(); _declarationCount = 0; }
            if (!_declarations.TryGetValue(key, out var bucket)) _declarations.Add(key, bucket = new());
            bucket.Add(location); _declarationCount++;
            return location;
        }
    }
    public static void Set(object target, DrawingSourceLocation location)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (location is null) throw new ArgumentNullException(nameof(location));
        lock (Gate) (_entries ??= new()).GetValue(target, static _ => new Entry()).Location = location;
    }
    public static void SetResource(DrawingResourceDictionary dictionary, object key, DrawingSourceLocation location)
    {
        if (dictionary is null) throw new ArgumentNullException(nameof(dictionary));
        if (key is null) throw new ArgumentNullException(nameof(key));
        if (location is null) throw new ArgumentNullException(nameof(location));
        if (!dictionary.ContainsKey(key)) throw new ArgumentException("Provenance requires an existing local resource key.", nameof(key));
        lock (Gate) ((_entries ??= new()).GetValue(dictionary, static _ => new Entry()).Resources ??= new())[key] = location;
    }
    public static DrawingSourceLocation? Get(object target)
    { if (target is null || _entries is null) return null; lock (Gate) return _entries?.TryGetValue(target, out var entry) == true ? entry.Location : null; }
    public static DrawingSourceLocation? GetResource(DrawingResourceDictionary dictionary, object key)
    { lock (Gate) return _entries?.TryGetValue(dictionary, out var entry) == true && entry.Resources?.TryGetValue(key, out var location) == true ? location : null; }
    internal static void InvalidateResource(DrawingResourceDictionary dictionary, object? key)
    {
        if (_entries is null) return;
        lock (Gate)
            if (_entries.TryGetValue(dictionary, out var entry) && entry.Resources is { } resources)
            { if (key is null) resources.Clear(); else resources.Remove(key); }
    }
    [Conditional("MXUI_SOURCE_MAPS")]
    public static void Register(object target, string path, string hash, int line, int column, int endLine, int endColumn, string kind)
        => Set(target, Declaration(path, hash, line, column, endLine, endColumn, kind));
    [Conditional("MXUI_SOURCE_MAPS")]
    public static void RegisterResource(DrawingResourceDictionary target, object key, string path, string hash, int line, int column, int endLine, int endColumn, string kind)
        => SetResource(target, key, Declaration(path, hash, line, column, endLine, endColumn, kind));
    public static T Mark<T>(T target, string path, string hash, int line, int column, int endLine, int endColumn, string kind) where T : class
    { Set(target, Declaration(path, hash, line, column, endLine, endColumn, kind)); return target; }
}
