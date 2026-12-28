using System.Collections.ObjectModel;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Immutable metrics for one visible line. Baseline and top are relative to the layout origin.
/// <see cref="Left"/> and <see cref="Width"/> describe the text without the whitespace at its end.</summary>
public readonly struct TextLineMetrics
{
    public int TextStart { get; }
    public int TextLength { get; }
    public double Left { get; }
    public double Top { get; }
    /// <summary>The width without the whitespace at the end of the line.</summary>
    public double Width { get; }
    public double Height { get; }
    public double Baseline { get; }
    public bool IsTrimmed { get; }
    /// <summary>How many characters at the end of the line are whitespace. They count in <see cref="TextLength"/>.</summary>
    public int TrailingWhitespaceLength { get; }
    /// <summary>The characters of the line break after this line: 0, 1 or 2. They do not count in <see cref="TextLength"/>.</summary>
    public int NewlineLength { get; }
    /// <summary>The width with the whitespace at the end of the line.</summary>
    public double WidthIncludingTrailingWhitespace { get; }
    /// <summary>The left edge with the trailing whitespace, which is on the left in a right-to-left line.</summary>
    public double OuterLeft { get; }

    public TextLineMetrics(int textStart, int textLength, double left, double top, double width, double height,
        double baseline, bool isTrimmed = false)
    {
        if (textStart < 0) throw new ArgumentOutOfRangeException(nameof(textStart));
        if (textLength < 0) throw new ArgumentOutOfRangeException(nameof(textLength));
        if (!IsFinite(left)) throw new ArgumentOutOfRangeException(nameof(left));
        if (!IsFiniteNonNegative(top)) throw new ArgumentOutOfRangeException(nameof(top));
        if (!IsFiniteNonNegative(width)) throw new ArgumentOutOfRangeException(nameof(width));
        if (!IsFiniteNonNegative(height)) throw new ArgumentOutOfRangeException(nameof(height));
        if (!IsFiniteNonNegative(baseline) || baseline < top || baseline > top + height)
            throw new ArgumentOutOfRangeException(nameof(baseline));
        TextStart = textStart;
        TextLength = textLength;
        Left = left;
        Top = top;
        Width = width;
        Height = height;
        Baseline = baseline;
        IsTrimmed = isTrimmed;
        WidthIncludingTrailingWhitespace = width;
        OuterLeft = left;
    }

    private TextLineMetrics(in TextLineMetrics line, int whitespace, int newline, double trailing, bool rightToLeft)
    {
        this = line;
        TrailingWhitespaceLength = whitespace;
        NewlineLength = newline;
        Width = line.Width - trailing;
        if (rightToLeft) Left = line.Left + trailing;
    }

    /// <summary>Split the measured line, which includes its trailing whitespace, into text and whitespace. The trailing
    /// width is the width of the last <see cref="TextLineEnd.Whitespace"/> characters.</summary>
    public TextLineMetrics WithLineEnd(string text, bool rightToLeft, double trailingWidth)
    {
        if (IsTrimmed) return this;
        var whitespace = TextLineEnd.Whitespace(text, TextStart, TextLength);
        var newline = TextLineEnd.Newline(text, TextStart + TextLength);
        if (whitespace == 0 && newline == 0) return this;
        return new TextLineMetrics(this, whitespace, newline,
            whitespace == 0 ? 0 : Math.Max(0, Math.Min(Width, trailingWidth)), rightToLeft);
    }

    private static bool IsFiniteNonNegative(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0;
    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}

/// <summary>One definition of a line's end for every layout engine.</summary>
public static class TextLineEnd
{
    /// <summary>The length of the whitespace at the end of a line. Direction controls among it belong to it (UAX #9 L1).</summary>
    public static int Whitespace(string text, int start, int length)
    {
        var first = start + length;
        for (var index = first - 1; index >= start; index--)
        {
            var c = text[index];
            if (c is '\u200e' or '\u200f' or >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069') continue;
            // No-break spaces are text: a line never ends inside them.
            if (c != '\u200b' && (!char.IsWhiteSpace(c) || c is '\u00a0' or '\u2007' or '\u202f')) break;
            first = index;
        }
        return start + length - first;
    }

    internal static int Newline(string text, int end)
        => end >= text.Length ? 0
            : text[end] == '\r' ? end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1
            : text[end] == '\n' ? 1 : 0;
}

/// <summary>Immutable aggregate and per-line metrics returned by a platform layout engine.</summary>
public sealed class TextLayoutMetrics
{
    // An aligned line is placed by subtraction, so adding its width can miss the edge by a rounding step.
    private const double Rounding = 1e-6;
    public Size Size { get; }
    public IReadOnlyList<TextLineMetrics> Lines { get; }
    public bool HasOverflow { get; }
    public int LineCount => Lines.Count;
    public double FirstBaseline => Lines.Count == 0 ? 0 : Lines[0].Baseline;
    public double LastBaseline => Lines.Count == 0 ? 0 : Lines[Lines.Count - 1].Baseline;

    public TextLayoutMetrics(Size size, IEnumerable<TextLineMetrics> lines, bool hasOverflow = false)
    {
        if (!IsFiniteNonNegative(size.Width) || !IsFiniteNonNegative(size.Height))
            throw new ArgumentOutOfRangeException(nameof(size));
        if (lines is null) throw new ArgumentNullException(nameof(lines));
        var owned = lines.ToArray();
        double previousBottom = 0;
        for (var i = 0; i < owned.Length; i++)
        {
            var line = owned[i];
            if (i > 0 && line.Top < previousBottom)
                throw new ArgumentException("Text lines must be ordered and cannot overlap vertically.", nameof(lines));
            if (!hasOverflow && (line.Left < -Rounding || line.Left + line.Width > size.Width + Rounding || line.Top + line.Height > size.Height))
                throw new ArgumentException("Non-overflowing text line metrics must fit inside the aggregate layout size.", nameof(lines));
            previousBottom = line.Top + line.Height;
        }
        Size = size;
        Lines = new ReadOnlyCollection<TextLineMetrics>(owned);
        HasOverflow = hasOverflow;
    }

    private static bool IsFiniteNonNegative(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0;
}
