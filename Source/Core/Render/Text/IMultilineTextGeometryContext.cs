namespace MicroSugar.Mxui.Rendering;

/// <summary>Which adjacent logical text element owns a caret at a shared boundary.</summary>
public enum TextCaretAffinity
{
    /// <summary>Leading edge of the following element; next line at a soft wrap.</summary>
    Downstream,
    /// <summary>Trailing edge of the preceding element; previous line at a soft wrap.</summary>
    Upstream
}

/// <summary>A UTF-16 text-element boundary plus its visual-side preference.</summary>
public readonly record struct TextCaretPosition
{
    public int TextPosition { get; }
    public TextCaretAffinity Affinity { get; }
    public TextCaretPosition(int textPosition, TextCaretAffinity affinity = TextCaretAffinity.Downstream)
    {
        if (textPosition < 0) throw new ArgumentOutOfRangeException(nameof(textPosition));
        if (affinity is not (TextCaretAffinity.Downstream or TextCaretAffinity.Upstream))
            throw new ArgumentOutOfRangeException(nameof(affinity));
        TextPosition = textPosition;
        Affinity = affinity;
    }
}

/// <summary>A caret query result. LineIndex is -1 for the virtual empty-text line.
/// IsInside describes the line's text advance box, not glyph ink.</summary>
public readonly record struct TextHitTestResult
{
    public TextCaretPosition Position { get; }
    public int LineIndex { get; }
    public bool IsInside { get; }
    public TextHitTestResult(TextCaretPosition position, int lineIndex, bool isInside)
    {
        if (lineIndex < -1) throw new ArgumentOutOfRangeException(nameof(lineIndex));
        Position = position;
        LineIndex = lineIndex;
        IsInside = isInside;
    }
}

/// <summary>Optional geometry for untrimmed paragraphs and soft-wrapped text.
/// Coordinates are layout-local logical units, independent of the drawing transform or DPI.
/// A backend can reject unsupported shaping or non-visible positions with NotSupportedException.</summary>
public interface IMultilineTextGeometryContext : ITextRangeGeometryContext
{
    /// <summary>Resolve a grapheme boundary and affinity using the actual drawing layout.
    /// CRLF is one text element. Affinity does not skip explicit paragraph separators.</summary>
    Rect GetCaretBounds(TextLayout layout, TextCaretPosition position);
    /// <summary>Choose the nearest visible line, then query its native visual text runs.
    /// The result preserves the selected side at soft wraps and bidi boundaries.</summary>
    TextHitTestResult HitTestText(TextLayout layout, Point point);
}
