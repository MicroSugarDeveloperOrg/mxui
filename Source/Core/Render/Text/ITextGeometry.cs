namespace MicroSugar.Mxui.Rendering;

/// <summary>Borrowed, layout-local geometry in DIP. Indices are absolute UTF-16 offsets.</summary>
public interface ITextGeometry
{
    TextHitTestResult HitTestPoint(Point point);
    Rect HitTestTextPosition(TextCaretPosition position);
    IReadOnlyList<Rect> HitTestTextRange(int start, int length);
}

/// <summary>Borrowed layout-thread service. Callers dispose the returned layout and formatter.</summary>
public interface ITextLayoutProvider
{
    TextLayout CreateTextLayout(TextLayoutRequest request);
    /// <exception cref="NotSupportedException">The backend cannot format this paragraph reliably.</exception>
    ITextFormatter CreateTextFormatter(TextLayoutRequest paragraph);
}

public interface ITextFormatter : IDisposable
{
    /// <summary>Continue at the previous line's end. Null indicates end of paragraph.</summary>
    IFormattedTextLine? FormatLine(int start, double width, IFormattedTextLine? previous = null);
}

/// <summary>Owned line lease. Length includes the newline. Geometry is relative to the line origin.</summary>
public interface IFormattedTextLine : ITextGeometry, IDisposable
{
    int Start { get; }
    int Length { get; }
    int NewlineLength { get; }
    /// <summary>How many characters before the newline are whitespace.</summary>
    int TrailingWhitespaceLength { get; }
    /// <summary>The width without the whitespace at the end of the line.</summary>
    double Width { get; }
    double WidthIncludingTrailingWhitespace { get; }
    double Height { get; }
    double Baseline { get; }
    /// <summary>
    /// Draw at the top left of the line box, not the paragraph. To reproduce the
    /// paragraph's physical alignment, include its line's left offset in the origin.
    /// Skia CPU and Core Text bitmap contexts replay the original visual line.
    /// Composed layouts keep justification and discretionary hyphens on multiline
    /// contexts. Other targets may reshape plain text without surrounding bidi context.
    /// </summary>
    void Draw(ITextLayoutContext context, Point origin);
}

internal sealed class BorrowedTextGeometry(TextLayout layout, ITextGeometry native) : ITextGeometry
{
    private int[]? _starts;
    private int Snap(int index, TextCaretAffinity side)
    {
        var text = layout.Request.Text;
        if (index < 0 || index > text.Length) throw new ArgumentOutOfRangeException(nameof(index));
        if (index == 0 || index == text.Length) return index;
        _starts ??= System.Globalization.StringInfo.ParseCombiningCharacters(text);
        var i = Array.BinarySearch(_starts, index);
        if (i >= 0) return index;
        if (side == TextCaretAffinity.Downstream) return _starts[~i - 1];
        return ~i == _starts.Length ? text.Length : _starts[~i];
    }

    public TextHitTestResult HitTestPoint(Point point)
    {
        layout.VerifyGeometryAccess();
        if (double.IsNaN(point.X) || double.IsNaN(point.Y) || double.IsInfinity(point.X) || double.IsInfinity(point.Y))
            throw new ArgumentOutOfRangeException(nameof(point));
        return native.HitTestPoint(point);
    }

    public Rect HitTestTextPosition(TextCaretPosition position)
    {
        layout.VerifyGeometryAccess();
        return native.HitTestTextPosition(new(Snap(position.TextPosition, position.Affinity), position.Affinity));
    }

    public IReadOnlyList<Rect> HitTestTextRange(int start, int length)
    {
        layout.VerifyGeometryAccess();
        if (start < 0 || length < 0 || start > layout.Request.Text.Length - length)
            throw new ArgumentOutOfRangeException(nameof(start));
        if (length == 0) return Array.Empty<Rect>();
        var first = Snap(start, TextCaretAffinity.Downstream);
        var end = Snap(start + length, TextCaretAffinity.Upstream);
        return native.HitTestTextRange(first, end - first);
    }
}
