namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingResourceDictionary
{
    private const int LookupCapacity = 128;
    private Dictionary<(object Key, object? Theme), LookupResult>? _lookups;
    private readonly struct LookupResult(bool found, object? value)
    {
        internal readonly bool Found = found;
        internal readonly object? Value = value;
    }

    private bool FindInGraph(object key, object? theme, out object? value)
    {
        // Framework type keys and short strings are immutable. Arbitrary user
        // keys/themes retain the uncached lookup path and their equality behavior.
        var cacheable = (key is Type || key is string { Length: <= 128 }) &&
            (theme is null || theme is string { Length: <= 128 });
        var lookup = (key, theme);
        if (cacheable && _lookups is not null && _lookups.TryGetValue(lookup, out var cached))
        { value = cached.Value; return cached.Found; }

        var version = _invalidationVersion;
        var found = TryFindResourceCore(key, theme, new HashSet<DrawingResourceDictionary>(), out value);
        // Foreign equality callbacks may mutate a graph while it is being read.
        // Never publish a result captured across that mutation.
        if (cacheable && version == _invalidationVersion)
        {
            _lookups ??= new();
            if (_lookups.Count >= LookupCapacity) _lookups.Clear();
            _lookups[lookup] = new(found, value);
        }
        return found;
    }
}
