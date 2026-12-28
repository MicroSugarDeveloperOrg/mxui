namespace MicroSugar.Mxui.Rendering;

/// <summary>Shared UAX #9 paragraph state for custom native-shaped line/column layout.
/// Returns ordering and explicit-control context only, never glyphs or estimated advances.</summary>
public sealed class TextBidiParagraph
{
    private readonly TextBidiLevels _levels;
    private readonly int _length;
    public TextLayoutDirection Direction => _levels.BaseLevel == 0 ? TextLayoutDirection.LeftToRight : TextLayoutDirection.RightToLeft;
    public TextBidiParagraph(string text, TextLayoutDirection direction = TextLayoutDirection.Auto)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (text.Length > RichTextDocument.MaximumTextLength || text.IndexOfAny(new[] { '\r', '\n' }) >= 0) throw new ArgumentException("One bounded paragraph is required.", nameof(text));
        _length = text.Length; _levels = new(text, direction);
    }
    public int LevelAt(int index) => index >= 0 && index < _length ? _levels.Levels[index] : throw new ArgumentOutOfRangeException(nameof(index));
    public string GetText(int start, int length) => _levels.NativeText.Substring(start, length);
    public TextFragmentContext GetContext(int start, int length)
    {
        if (start < 0 || length < 0 || start > _length - length) throw new ArgumentOutOfRangeException(nameof(start));
        var prefix = _levels.Prefix(start); return new(prefix, TextBidiLevels.CloseControls(prefix + GetText(start, length)), Direction);
    }
    /// <summary>Ascending physical inline order for contiguous logical ranges on one soft line.
    /// The native layout inside each range still owns shaping and internal bidi order.</summary>
    public IReadOnlyList<int> VisualOrder(IReadOnlyList<(int Start, int Length)> ranges)
    {
        if (ranges is null) throw new ArgumentNullException(nameof(ranges));
        if (ranges.Count == 0) return Array.Empty<int>();
        var start = ranges[0].Start; var end = start;
        foreach (var range in ranges)
        { if (range.Start != end || range.Length <= 0 || range.Start < 0 || range.Start > _length - range.Length) throw new ArgumentException("Ranges must be contiguous and nonempty.", nameof(ranges)); end += range.Length; }
        var levels = _levels.LineLevels(start, end - start); var order = Enumerable.Range(0, ranges.Count).ToArray();
        var maximum = ranges.Max(r => (int)levels[r.Start - start]); var minimumOdd = ranges.Select(r => (int)levels[r.Start - start]).Where(l => (l & 1) != 0).DefaultIfEmpty(int.MaxValue).Min();
        for (var level = maximum; level >= minimumOdd; level--)
            for (var at = 0; at < order.Length;)
            {
                if (levels[ranges[order[at]].Start - start] < level) { at++; continue; }
                var begin = at++; while (at < order.Length && levels[ranges[order[at]].Start - start] >= level) at++;
                Array.Reverse(order, begin, at - begin);
            }
        return Array.AsReadOnly(order);
    }
}
