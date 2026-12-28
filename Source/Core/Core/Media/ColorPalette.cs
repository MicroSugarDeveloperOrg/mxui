using System.Collections;

namespace MicroSugar.Mxui.Media;

/// <summary>A named color, independent of UI controls and theme brushes.</summary>
public sealed class ColorPaletteEntry
{
    public string Name { get; }
    public Color Color { get; }
    public ColorPaletteEntry(string name, Color color)
    { Name = name ?? throw new ArgumentNullException(nameof(name)); Color = color; }
    public override string ToString() => Name.Length == 0 ? Color.ToHtml() : Name + " " + Color.ToHtml();
}

/// <summary>An immutable, ordered snapshot of application-defined swatches.</summary>
public sealed class ColorPalette : IReadOnlyList<ColorPaletteEntry>
{
    private readonly ColorPaletteEntry[] _entries;
    public ColorPalette(IEnumerable<ColorPaletteEntry> entries)
    {
        if (entries is null) throw new ArgumentNullException(nameof(entries));
        _entries = entries.ToArray();
        if (_entries.Any(entry => entry is null)) throw new ArgumentException("Palette entries cannot be null.", nameof(entries));
    }
    public int Count => _entries.Length;
    public ColorPaletteEntry this[int index] => _entries[index];
    public IEnumerator<ColorPaletteEntry> GetEnumerator() => ((IEnumerable<ColorPaletteEntry>)_entries).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
