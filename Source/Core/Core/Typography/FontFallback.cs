using System.Globalization;

namespace MicroSugar.Mxui.Typography;

/// <summary>One inclusive code point range (standard UnicodeRangeSegment).</summary>
public readonly record struct UnicodeRangeSegment
{
    public int Start { get; }
    public int End { get; }
    public UnicodeRangeSegment(int start, int end)
    {
        if (start < 0 || end > 0x10FFFF || end < start) throw new ArgumentOutOfRangeException(nameof(start));
        Start = start; End = end;
    }
    public bool Contains(int codepoint) => codepoint >= Start && codepoint <= End;
}

/// <summary>A set of code point ranges (standard UnicodeRange), written as in CSS: "U+0000-007F, U+4E00-9FFF, U+20AC".</summary>
public readonly record struct UnicodeRange
{
    private readonly UnicodeRangeSegment[]? _segments;
    public UnicodeRange(IEnumerable<UnicodeRangeSegment> segments) => _segments = segments?.ToArray() ?? throw new ArgumentNullException(nameof(segments));
    /// <summary>Every code point.</summary>
    public static UnicodeRange Default { get; } = new(new[] { new UnicodeRangeSegment(0, 0x10FFFF) });
    public IReadOnlyList<UnicodeRangeSegment> Segments => _segments ?? Default._segments!;
    public bool Contains(int codepoint) { foreach (var segment in Segments) if (segment.Contains(codepoint)) return true; return false; }

    public static UnicodeRange Parse(string text)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        var segments = new List<UnicodeRangeSegment>();
        foreach (var part in text.Split(','))
        {
            var item = part.Trim();
            if (!item.StartsWith("U+", StringComparison.OrdinalIgnoreCase)) throw new FormatException($"Invalid Unicode range '{item}' (expected U+XXXX or U+XXXX-YYYY).");
            item = item[2..];
            var dash = item.IndexOf('-');
            if (dash < 0 && item.Contains('?'))
                segments.Add(new(Hex(item.Replace('?', '0')), Hex(item.Replace('?', 'F'))));
            else if (dash < 0) { var single = Hex(item); segments.Add(new(single, single)); }
            else segments.Add(new(Hex(item[..dash]), Hex(item[(dash + 1)..].TrimStart('U', 'u', '+'))));
        }
        return new UnicodeRange(segments);

        static int Hex(string value) => int.TryParse(value.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var number) && number is >= 0 and <= 0x10FFFF
            ? number : throw new FormatException($"Invalid code point '{value}'.");
    }
    public override string ToString() => string.Join(", ", Segments.Select(segment =>
        segment.Start == segment.End ? $"U+{segment.Start:X4}" : $"U+{segment.Start:X4}-{segment.End:X4}"));
}

/// <summary>An application font fallback (standard FontFallback): characters in <see cref="UnicodeRange"/> missing from the
/// requested font are looked up in <see cref="FontFamily"/> before the platform's own fallback.</summary>
public sealed record FontFallback(FontFamily FontFamily, UnicodeRange UnicodeRange)
{
    public FontFallback(FontFamily fontFamily) : this(fontFamily, UnicodeRange.Default) { }
}
