using System.Globalization;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Immutable inline formatting. Null fields inherit the control's font/foreground.</summary>
public enum TextRunFontVariant { Normal, SmallCaps, AllSmallCaps }
public sealed record TextRunStyle(FontDescriptor? Font = null, Color? Color = null)
{
    private double _horizontalScale = 1;
    /// <summary>Font width synthesis, shared by measurement, glyph ink and caret/range geometry.</summary>
    public double HorizontalScale { get => _horizontalScale; init { if (double.IsNaN(value) || double.IsInfinity(value) || value < .25 || value > 4) throw new ArgumentOutOfRangeException(nameof(value)); _horizontalScale = value; } }
    private TextRunFontVariant _variant;
    /// <summary>Synthetic small caps retain source offsets; no source text is rewritten.</summary>
    public TextRunFontVariant FontVariant { get => _variant; init { if ((uint)value > 2) throw new ArgumentOutOfRangeException(nameof(value)); _variant = value; } }
    /// <summary>Lines drawn with the run (underline, strikethrough, overline); they do not affect layout.</summary>
    public TextDecorationKind Decorations { get; init; }
    /// <summary>Standard inline Background: painted behind the run's text (font box), without affecting layout.</summary>
    public Brush? Background { get; init; }
    private BaselineAlignment _baselineAlignment;
    /// <summary>Where the run sits on its line (standard Inline.BaselineAlignment); it affects line height, ink, caret and
    /// hit-testing alike. Baseline (the default) keeps the run on the line's baseline.</summary>
    public BaselineAlignment BaselineAlignment { get => _baselineAlignment; init { if ((uint)value > (uint)BaselineAlignment.Superscript) throw new ArgumentOutOfRangeException(nameof(value)); _baselineAlignment = value; } }
}

/// <summary>Vertical placement of a run or inline object on its line (standard BaselineAlignment). Top, Center and
/// Bottom align with the line box; TextTop and TextBottom with the line's text extent; Superscript and Subscript
/// raise or lower the baseline by a fraction of the text block's font size.</summary>
public enum BaselineAlignment { Baseline, Top, Center, Bottom, TextTop, TextBottom, Subscript, Superscript }

/// <summary>Text decoration lines for a run (standard XAML TextDecorations).</summary>
[Flags]
public enum TextDecorationKind { None = 0, Underline = 1, Strikethrough = 2, Overline = 4, Baseline = 8 }

public sealed record RichTextRun
{
    public string Text { get; }
    public TextRunStyle Style { get; }
    public TextInlineObject? InlineObject { get; }
    public RichTextRun(string text, TextRunStyle? style = null)
        : this(text, style, null) { }
    public RichTextRun(string text, TextRunStyle? style, TextInlineObject? inlineObject)
    {
        Text = text ?? throw new ArgumentNullException(nameof(text)); Style = style ?? new(); InlineObject = inlineObject;
        if (inlineObject is not null && text != "\uFFFC") throw new ArgumentException("Inline objects require exactly one U+FFFC slot.", nameof(text));
    }
}

/// <summary>Immutable UTF-16 document; formatting and edits cannot split a grapheme or CRLF.
/// This object owns no native resources. Adjacent equivalent formatting is normalized.</summary>
public sealed class RichTextDocument
{
    public const int MaximumRuns = 4096;
    public const int MaximumTextLength = 65536;
    public IReadOnlyList<RichTextRun> Runs { get; }
    public string Text { get; }
    public RichTextDocument(IEnumerable<RichTextRun> runs)
    {
        if (runs is null) throw new ArgumentNullException(nameof(runs));
        var owned = new List<RichTextRun>(); var total = 0;
        var text = new System.Text.StringBuilder(); TextRunStyle? current = null;
        foreach (var run in runs)
        {
            if (run is null) throw new ArgumentException("Runs cannot contain null.", nameof(runs));
            if (run.Text.Length > MaximumTextLength - total) throw new ArgumentException("Rich text exceeds the text budget.", nameof(runs));
            total += run.Text.Length;
            if (run.Text.Length == 0) continue;
            if (run.InlineObject is not null)
            {
                if (current is not null) { owned.Add(new(text.ToString(), current)); text.Clear(); current = null; }
                owned.Add(run); if (owned.Count >= MaximumRuns) throw new ArgumentException("Rich text exceeds the run budget.", nameof(runs)); continue;
            }
            if (current is not null && !SameStyle(current, run.Style))
            { owned.Add(new RichTextRun(text.ToString(), current)); text.Clear(); }
            current = run.Style; text.Append(run.Text);
            if (owned.Count >= MaximumRuns) throw new ArgumentException("Rich text exceeds the run budget.", nameof(runs));
        }
        if (current is not null) owned.Add(new RichTextRun(text.ToString(), current));
        Text = string.Concat(owned.Select(run => run.Text));
        var boundaries = new HashSet<int>(StringInfo.ParseCombiningCharacters(Text)) { Text.Length };
        var offset = 0;
        foreach (var run in owned)
        {
            offset += run.Text.Length;
            if (!boundaries.Contains(offset)) throw new ArgumentException("Formatting cannot split a text element.", nameof(runs));
        }
        Runs = owned.AsReadOnly();
    }
    public static RichTextDocument FromText(string text, TextRunStyle? style = null) => new(new[] { new RichTextRun(text, style) });
    public RichTextDocument GetFragment(int start, int length)
    { ValidateRange(start, length); return new(Slice(start, length)); }
    public RichTextDocument Replace(int start, int length, RichTextDocument fragment)
    {
        ValidateRange(start, length);
        if (fragment is null) throw new ArgumentNullException(nameof(fragment));
        var runs = Slice(0, start); runs.AddRange(fragment.Runs);
        runs.AddRange(Slice(start + length, Text.Length - start - length));
        return NormalizeEditedRuns(runs);
    }

    public TextRunStyle StyleAt(int position, bool upstream = false)
    {
        ValidateRange(position, 0);
        var offset = 0;
        foreach (var run in Runs)
        {
            var end = offset + run.Text.Length;
            if (position < end || upstream && position == end) return run.Style;
            offset = end;
        }
        return Runs.Count == 0 ? new() : Runs[^1].Style;
    }
    public RichTextDocument Replace(int start, int length, string replacement, TextRunStyle? insertionStyle = null)
    {
        ValidateRange(start, length);
        if (replacement is null) throw new ArgumentNullException(nameof(replacement));
        var runs = Slice(0, start);
        if (replacement.Length > 0) runs.Add(new RichTextRun(replacement, insertionStyle ?? StyleAt(start, upstream: true)));
        runs.AddRange(Slice(start + length, Text.Length - start - length));
        return NormalizeEditedRuns(runs);
    }
    public RichTextDocument ApplyStyle(int start, int length, TextRunStyle style)
    {
        ValidateRange(start, length);
        if (style is null) throw new ArgumentNullException(nameof(style));
        if (length == 0) return this;
        var runs = Slice(0, start);
        runs.AddRange(Slice(start, length).Select(run => new RichTextRun(run.Text, style, run.InlineObject)));
        runs.AddRange(Slice(start + length, Text.Length - start - length));
        return new RichTextDocument(runs);
    }
    // Joining an inserted combining mark or CRLF can create a new grapheme across
    // old run boundaries. The resulting text element inherits its leading character.
    private static RichTextDocument NormalizeEditedRuns(List<RichTextRun> runs)
    {
        var text = string.Concat(runs.Select(run => run.Text));
        if (text.Length > MaximumTextLength) throw new ArgumentException("Rich text exceeds the text budget.");
        var boundaries = StringInfo.ParseCombiningCharacters(text);
        var normalized = new List<RichTextRun>(); var runIndex = 0; var runEnd = runs.Count == 0 ? 0 : runs[0].Text.Length;
        for (var i = 0; i < boundaries.Length; i++)
        {
            var start = boundaries[i]; var end = i + 1 < boundaries.Length ? boundaries[i + 1] : text.Length;
            while (start >= runEnd && runIndex + 1 < runs.Count) runEnd += runs[++runIndex].Text.Length;
            normalized.Add(new RichTextRun(text.Substring(start, end - start), runs[runIndex].Style, runs[runIndex].InlineObject));
        }
        return new RichTextDocument(normalized);
    }
    private List<RichTextRun> Slice(int start, int length)
    {
        var result = new List<RichTextRun>(); var offset = 0;
        foreach (var run in Runs)
        {
            var left = Math.Max(start, offset); var right = Math.Min(start + length, offset + run.Text.Length);
            if (right > left) result.Add(new RichTextRun(run.Text.Substring(left - offset, right - left), run.Style, run.InlineObject));
            offset += run.Text.Length;
        }
        return result;
    }
    private void ValidateRange(int start, int length)
    {
        if (start < 0 || length < 0 || start > Text.Length - length) throw new ArgumentOutOfRangeException(nameof(start));
        var boundaries = StringInfo.ParseCombiningCharacters(Text);
        bool Boundary(int value) => value == Text.Length || Array.BinarySearch(boundaries, value) >= 0;
        if (!Boundary(start) || !Boundary(start + length)) throw new ArgumentException("The range splits a text element.", nameof(start));
    }
    internal static bool SameFont(FontDescriptor? a, FontDescriptor? b) => ReferenceEquals(a, b) || a is not null && b is not null &&
        a.Family.Equals(b.Family) && a.FontSize == b.FontSize && a.Weight == b.Weight && a.Style == b.Style;
    internal static bool SameTypography(TextRunStyle a, TextRunStyle b) => SameFont(a.Font, b.Font) && a.HorizontalScale == b.HorizontalScale && a.FontVariant == b.FontVariant &&
        a.BaselineAlignment == b.BaselineAlignment;
    internal static bool SameStyle(TextRunStyle a, TextRunStyle b) => SameTypography(a, b) && a.Color == b.Color && a.Decorations == b.Decorations && Equals(a.Background, b.Background);
}
