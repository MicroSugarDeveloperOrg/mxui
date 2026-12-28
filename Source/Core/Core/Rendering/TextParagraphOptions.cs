namespace MicroSugar.Mxui.Rendering;

/// <summary>A provider-owned break inside a paragraph. Positions use UTF-16 boundaries.</summary>
public readonly record struct TextBreakOpportunity(int Position, bool Hyphen = false);

/// <summary>Immutable language-specific break data. The caller owns language dictionaries;
/// providers must return stable results for the lifetime of a retained layout.</summary>
public interface ITextLineBreakProvider
{
    IReadOnlyList<TextBreakOpportunity> GetBreaks(string paragraph, string? language);
}

/// <summary>Optional paragraph composition. Justify expands ordinary spaces on soft-wrapped
/// non-final lines; it does not stretch glyphs, NBSP, final lines or explicit breaks.</summary>
public sealed record TextParagraphOptions(bool Justify = false, ITextLineBreakProvider? BreakProvider = null)
{
    /// <summary>Default ink for formatted lines. Individual rich runs may override it.</summary>
    public Media.Color DefaultForeground { get; init; } = Media.Colors.Black;
    private TextLayoutAlignment? _physicalAlignment;
    /// <summary>Optional physical left/center/right alignment (Start/Center/End), independent
    /// of each paragraph's bidi direction. Null preserves logical leading/trailing alignment.</summary>
    public TextLayoutAlignment? PhysicalAlignment
    {
        get => _physicalAlignment;
        init
        {
            if (value is { } alignment && alignment is < TextLayoutAlignment.Start or > TextLayoutAlignment.End) throw new ArgumentOutOfRangeException(nameof(value));
            _physicalAlignment = value;
        }
    }
}

/// <summary>A bounded snapshot of application-supplied language/word hyphenation data.
/// No heuristic syllable splitting or implicit dictionary downloads are performed.</summary>
public sealed class DictionaryTextLineBreakProvider : ITextLineBreakProvider
{
    private readonly Dictionary<(string Language, string Word), int[]> words = new();
    public DictionaryTextLineBreakProvider(IEnumerable<(string Language, string Word, IReadOnlyList<int> Positions)> entries)
    {
        if (entries is null) throw new ArgumentNullException(nameof(entries));
        var total = 0;
        foreach (var entry in entries)
        {
            if (++total > 4096 || string.IsNullOrWhiteSpace(entry.Language) || string.IsNullOrEmpty(entry.Word) || entry.Word.Length > 256 || entry.Positions is null || entry.Positions.Count > 128)
                throw new ArgumentException("Invalid or over-budget hyphenation dictionary.", nameof(entries));
            var boundaries = System.Globalization.StringInfo.ParseCombiningCharacters(entry.Word);
            var positions = entry.Positions.Distinct().OrderBy(p => p).ToArray();
            if (positions.Length > 128 || positions.Any(p => p <= 0 || p >= entry.Word.Length || Array.BinarySearch(boundaries, p) < 0))
                throw new ArgumentException("Hyphenation positions must be internal text-element boundaries.", nameof(entries));
            words.Add((entry.Language.ToLowerInvariant(), entry.Word), positions);
        }
    }
    public IReadOnlyList<TextBreakOpportunity> GetBreaks(string paragraph, string? language)
    {
        if (paragraph is null) throw new ArgumentNullException(nameof(paragraph));
        var result = new List<TextBreakOpportunity>();
        if (language is null) return result;
        for (var start = 0; start < paragraph.Length;)
        {
            while (start < paragraph.Length && !char.IsLetter(paragraph, start)) start += char.IsSurrogatePair(paragraph, start) ? 2 : 1;
            var end = start;
            while (end < paragraph.Length && (char.IsLetter(paragraph, end) ||
                System.Globalization.CharUnicodeInfo.GetUnicodeCategory(paragraph, end) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark))
                end += char.IsSurrogatePair(paragraph, end) ? 2 : 1;
            if (end == start) break;
            if (words.TryGetValue((language.ToLowerInvariant(), paragraph.Substring(start, end - start)), out var positions))
                foreach (var p in positions) result.Add(new TextBreakOpportunity(start + p, true));
            start = end;
        }
        return result.AsReadOnly();
    }
}
