using System.Globalization;
using MicroSugar.Mxui.Markup;

namespace MicroSugar.Mxui.Typography;

/// <summary>OpenType width class (usWidthClass 1–9). Backends without a matching face keep the normal width.</summary>
public enum FontStretch
{
    UltraCondensed = 1, ExtraCondensed = 2, Condensed = 3, SemiCondensed = 4, Normal = 5,
    SemiExpanded = 6, Expanded = 7, ExtraExpanded = 8, UltraExpanded = 9
}

/// <summary>One OpenType feature setting applied to a whole run, such as <c>liga=0</c> or <c>smcp</c>.</summary>
public readonly struct FontFeature : IEquatable<FontFeature>
{
    public string Tag { get; }
    /// <summary>0 disables the feature, 1 enables it; alternates use larger indices.</summary>
    public int Value { get; }

    public FontFeature(string tag, int value = 1)
    {
        if (tag is null || tag.Length != 4 || tag.Any(c => c < 0x20 || c > 0x7e))
            throw new ArgumentException("An OpenType feature tag is four printable ASCII characters.", nameof(tag));
        if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
        Tag = tag; Value = value;
    }

    /// <summary>Parses <c>tag</c>, <c>+tag</c>, <c>-tag</c> or <c>tag=value</c>.</summary>
    public static FontFeature Parse(string text)
    {
        var value = (text ?? throw new ArgumentNullException(nameof(text))).Trim();
        if (value.StartsWith("+", StringComparison.Ordinal)) return new(value.Substring(1).Trim(), 1);
        if (value.StartsWith("-", StringComparison.Ordinal)) return new(value.Substring(1).Trim(), 0);
        var equals = value.IndexOf('=');
        if (equals < 0) return new(value, 1);
        var setting = value.Substring(equals + 1).Trim();
        var number = setting switch
        {
            "on" or "true" => 1, "off" or "false" => 0,
            _ => int.Parse(setting, NumberStyles.None, CultureInfo.InvariantCulture)
        };
        return new(value.Substring(0, equals).Trim(), number);
    }

    public bool Equals(FontFeature other) => string.Equals(Tag, other.Tag, StringComparison.Ordinal) && Value == other.Value;
    public override bool Equals(object? obj) => obj is FontFeature other && Equals(other);
    public override int GetHashCode() => unchecked((Tag?.GetHashCode() ?? 0) * 397 ^ Value);
    public override string ToString() => Value == 1 ? Tag : Tag + "=" + Value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Immutable OpenType feature settings, written in XAML as <c>"liga=0, smcp"</c>.
/// Later settings for the same tag replace earlier ones.</summary>
[XamlValue("font-features")]
public sealed class FontFeatureCollection : IReadOnlyList<FontFeature>, IEquatable<FontFeatureCollection>
{
    public static FontFeatureCollection Empty { get; } = new(Array.Empty<FontFeature>());
    private readonly FontFeature[] _items;

    public FontFeatureCollection(IEnumerable<FontFeature> features)
    {
        if (features is null) throw new ArgumentNullException(nameof(features));
        var ordered = new List<FontFeature>();
        foreach (var feature in features)
        {
            if (feature.Tag is null) throw new ArgumentException("Default feature values are not valid.", nameof(features));
            ordered.RemoveAll(existing => existing.Tag == feature.Tag);
            ordered.Add(feature);
        }
        _items = ordered.ToArray();
    }

    public static FontFeatureCollection Parse(string value)
    {
        if (value is null) throw new ArgumentNullException(nameof(value));
        return new(value.Split(',').Select(part => part.Trim()).Where(part => part.Length > 0).Select(FontFeature.Parse));
    }

    public int Count => _items.Length;
    public FontFeature this[int index] => _items[index];
    public IEnumerator<FontFeature> GetEnumerator() => ((IEnumerable<FontFeature>)_items).GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => _items.GetEnumerator();

    /// <summary>CSS <c>font-feature-settings</c> and Android <c>setFontFeatureSettings</c> syntax.</summary>
    public string ToCss() => _items.Length == 0 ? "normal" :
        string.Join(", ", _items.Select(feature => "\"" + CssTag(feature.Tag) + "\" " + feature.Value.ToString(CultureInfo.InvariantCulture)));

    private static string CssTag(string tag) => string.Concat(tag.Select(static character =>
        character is '"' or '\\' or ';' ? "\\" + ((int)character).ToString("X6", CultureInfo.InvariantCulture) : character.ToString()));

    public bool Equals(FontFeatureCollection? other) => ReferenceEquals(this, other) || other is not null && _items.SequenceEqual(other._items);
    public override bool Equals(object? obj) => obj is FontFeatureCollection other && Equals(other);
    public override int GetHashCode()
    {
        unchecked { var hash = 17; foreach (var item in _items) hash = hash * 31 + item.GetHashCode(); return hash; }
    }
    public override string ToString() => string.Join(", ", _items.Select(item => item.ToString()));
}
