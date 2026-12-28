namespace MicroSugar.Mxui.DrawControls;

public enum DrawingResourcePathKind { Merged, Theme }
public sealed record DrawingResourcePathStep(DrawingResourcePathKind Kind, int Index = -1, object? Theme = null);

/// <summary>Explicit live lookup for tools. The dictionary is borrowed; do not mutate it implicitly.
/// Normal rendering lookup neither collects paths nor allocates this result.</summary>
public sealed class DrawingResourceResolution
{
    public DrawingResourceDictionary Dictionary { get; }
    public object? Value { get; }
    public IReadOnlyList<DrawingResourcePathStep> Path { get; }
    internal DrawingResourceResolution(DrawingResourceDictionary dictionary, object? value, IEnumerable<DrawingResourcePathStep> path)
    { Dictionary = dictionary; Value = value; Path = Array.AsReadOnly(path.ToArray()); }
}

public sealed partial class DrawingResourceDictionary
{
    /// <summary>Same precedence as TryFindResource: selected theme, default theme, local, then last merged first.
    /// Null entries are successful matches. This is an opt-in diagnostic query, never a resource-value cache.</summary>
    public bool TryFindResourceWithSource(object key, object? theme, out DrawingResourceResolution? resolution)
    {
        key = ValidateKey(key);
        return Resolve(this, theme, new HashSet<DrawingResourceDictionary>(), new List<DrawingResourcePathStep>(), out resolution);
        bool Resolve(DrawingResourceDictionary dictionary, object? variant, HashSet<DrawingResourceDictionary> seen,
            List<DrawingResourcePathStep> path, out DrawingResourceResolution? match)
        {
            if (dictionary._themes is not { Count: > 0 } && dictionary._merged is not { Count: > 0 })
            {
                if (dictionary._entries is not null && dictionary._entries.TryGetValue(key, out var plain))
                { match = new(dictionary, plain, path); return true; }
                match = null; return false;
            }
            if (!dictionary.ContainsResources() || !seen.Add(dictionary)) { match = null; return false; }
            DrawingResourceResolution? result = null;
            bool Theme(object name)
            {
                if (dictionary._themes is null || !dictionary._themes.TryGetValue(name, out var child)) return false;
                path.Add(new(DrawingResourcePathKind.Theme, Theme: name));
                var found = Resolve(child, null, seen, path, out var themed); path.RemoveAt(path.Count - 1);
                if (found) result = themed; return found;
            }
            if (variant is not null && Theme(variant) || Theme("default")) { match = result; return true; }
            if (dictionary._entries is not null && dictionary._entries.TryGetValue(key, out var value))
            { match = new(dictionary, value, path); return true; }
            if (dictionary._merged is not null)
            {
                for (var index = dictionary._merged.Count - 1; index >= 0; index--)
                {
                    path.Add(new(DrawingResourcePathKind.Merged, index));
                    var found = Resolve(dictionary._merged[index], variant, seen, path, out match); path.RemoveAt(path.Count - 1);
                    if (found) return true;
                }
            }
            match = null; return false;
        }
    }
}
