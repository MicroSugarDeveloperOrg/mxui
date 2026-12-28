using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Line breaking requested from a text layout backend.</summary>
public enum TextLayoutWrapping
{
    /// <summary>Only explicit paragraph breaks create new lines.</summary>
    NoWrap,
    /// <summary>Wrap at Unicode line-break opportunities and split an overlong run when required.</summary>
    Wrap
}

/// <summary>Horizontal placement inside the constrained layout width.</summary>
public enum TextLayoutAlignment
{
    /// <summary>The leading edge after resolving paragraph direction.</summary>
    Start,
    Center,
    /// <summary>The trailing edge after resolving paragraph direction.</summary>
    End
}

/// <summary>How content that exceeds the width, height or line limit is represented.</summary>
public enum TextLayoutTrimming { None, CharacterEllipsis, WordEllipsis }

/// <summary>Paragraph direction. Auto lets the native Unicode bidi implementation resolve it.</summary>
public enum TextLayoutDirection { Auto, LeftToRight, RightToLeft }

/// <summary>
/// Immutable Core input and cache key for platform text layout. Dimensions and font sizes use logical pixels.
/// Positive infinity means unconstrained in that dimension; zero is a valid collapsed constraint.
/// </summary>
public sealed class TextLayoutRequest : IEquatable<TextLayoutRequest>
{
    public string Text { get; }
    public FontDescriptor Style { get; }
    public Size Constraint { get; }
    public TextLayoutWrapping Wrapping { get; }
    public TextLayoutAlignment Alignment { get; }
    public TextLayoutTrimming Trimming { get; }
    public TextLayoutDirection Direction { get; }
    /// <summary>Maximum visible lines, or null for no explicit line-count limit.</summary>
    public int? MaxLines { get; }
    /// <summary>Explicit line-box height in logical pixels, or null for the native font line height.</summary>
    public double? LineHeight { get; }
    /// <summary>Optional BCP-47 language preference. Native font fallback and shaping remain platform-owned.</summary>
    public string? Language { get; }
    public RichTextDocument? RichText { get; }
    public TextParagraphOptions? ParagraphOptions { get; }
    /// <summary>Advisory hint for read-only labels likely to be reconstructed unchanged.
    /// Backends may share bounded immutable measurement data, never live layout/native resources.
    /// This nonsemantic hint does not participate in request equality.</summary>
    public bool PreferSharedMeasurements { get; init; }

    private double _lineSpacing;
    /// <summary>Extra logical pixels added to every line box after LineHeight or the native height is chosen.</summary>
    public double LineSpacing
    {
        get => _lineSpacing;
        init => _lineSpacing = !IsFinite(value) ? throw new ArgumentOutOfRangeException(nameof(LineSpacing)) : value;
    }

    /// <summary>The line box height backends use: LineHeight (or the native height) plus LineSpacing, never below one pixel when spacing is set.</summary>
    public double ResolveLineHeight(double naturalHeight) =>
        _lineSpacing == 0 ? LineHeight ?? naturalHeight : Math.Max(1, (LineHeight ?? naturalHeight) + _lineSpacing);

    // Preserve the original runtime signature; advanced options use the extended constructor.
    public TextLayoutRequest(string text, FontDescriptor? style, Size? constraint, TextLayoutWrapping wrapping,
        TextLayoutAlignment alignment, TextLayoutTrimming trimming, TextLayoutDirection direction,
        int? maxLines, double? lineHeight, string? language)
        : this(text, style, constraint, wrapping, alignment, trimming, direction, maxLines, lineHeight, language, null, null) { }

    public TextLayoutRequest(
        string text,
        FontDescriptor? style = null,
        Size? constraint = null,
        TextLayoutWrapping wrapping = TextLayoutWrapping.NoWrap,
        TextLayoutAlignment alignment = TextLayoutAlignment.Start,
        TextLayoutTrimming trimming = TextLayoutTrimming.None,
        TextLayoutDirection direction = TextLayoutDirection.Auto,
        int? maxLines = null,
        double? lineHeight = null,
        string? language = null,
        RichTextDocument? richText = null,
        TextParagraphOptions? paragraphOptions = null)
    {
        Text = text ?? throw new ArgumentNullException(nameof(text));
        Style = style ?? new FontDescriptor();
        Constraint = constraint ?? Size.Infinite;
        ValidateConstraint(Constraint);
        if (wrapping != TextLayoutWrapping.NoWrap && wrapping != TextLayoutWrapping.Wrap)
            throw new ArgumentOutOfRangeException(nameof(wrapping));
        if (alignment != TextLayoutAlignment.Start && alignment != TextLayoutAlignment.Center && alignment != TextLayoutAlignment.End)
            throw new ArgumentOutOfRangeException(nameof(alignment));
        if (trimming != TextLayoutTrimming.None && trimming != TextLayoutTrimming.CharacterEllipsis && trimming != TextLayoutTrimming.WordEllipsis)
            throw new ArgumentOutOfRangeException(nameof(trimming));
        if (direction != TextLayoutDirection.Auto && direction != TextLayoutDirection.LeftToRight && direction != TextLayoutDirection.RightToLeft)
            throw new ArgumentOutOfRangeException(nameof(direction));
        if (maxLines is <= 0) throw new ArgumentOutOfRangeException(nameof(maxLines));
        if (lineHeight is not null && (!IsFinite(lineHeight.Value) || lineHeight.Value <= 0))
            throw new ArgumentOutOfRangeException(nameof(lineHeight));
        if (language is not null && string.IsNullOrWhiteSpace(language))
            throw new ArgumentException("Language cannot be empty or whitespace.", nameof(language));
        if (richText is not null && !string.Equals(richText.Text, Text, StringComparison.Ordinal))
            throw new ArgumentException("Rich text must describe exactly the request text.", nameof(richText));

        Wrapping = wrapping;
        Alignment = alignment;
        Trimming = trimming;
        Direction = direction;
        MaxLines = maxLines;
        LineHeight = lineHeight;
        Language = language;
        RichText = richText; ParagraphOptions = paragraphOptions;
    }

    public bool Equals(TextLayoutRequest? other) => ReferenceEquals(this, other) || other is not null &&
        string.Equals(Text, other.Text, StringComparison.Ordinal) &&
        Style.Equals(other.Style) && _lineSpacing.Equals(other._lineSpacing) &&
        Constraint == other.Constraint && Wrapping == other.Wrapping && Alignment == other.Alignment &&
        Trimming == other.Trimming && Direction == other.Direction && MaxLines == other.MaxLines &&
        LineHeight == other.LineHeight && string.Equals(Language, other.Language, StringComparison.Ordinal) &&
        ReferenceEquals(RichText, other.RichText) && Equals(ParagraphOptions, other.ParagraphOptions);

    public override bool Equals(object? obj) => obj is TextLayoutRequest other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            var hash = 17;
            hash = hash * 31 + StringComparer.Ordinal.GetHashCode(Text);
            hash = hash * 31 + Style.GetHashCode();
            hash = hash * 31 + _lineSpacing.GetHashCode();
            hash = hash * 31 + Constraint.GetHashCode();
            hash = hash * 31 + Wrapping.GetHashCode();
            hash = hash * 31 + Alignment.GetHashCode();
            hash = hash * 31 + Trimming.GetHashCode();
            hash = hash * 31 + Direction.GetHashCode();
            hash = hash * 31 + MaxLines.GetHashCode();
            hash = hash * 31 + LineHeight.GetHashCode();
            hash = hash * 31 + (Language is null ? 0 : StringComparer.Ordinal.GetHashCode(Language));
            hash = hash * 31 + (RichText?.GetHashCode() ?? 0);
            hash = hash * 31 + (ParagraphOptions?.GetHashCode() ?? 0);
            return hash;
        }
    }

    private static void ValidateConstraint(Size constraint)
    {
        if (!IsConstraint(constraint.Width) || !IsConstraint(constraint.Height))
            throw new ArgumentOutOfRangeException(nameof(constraint));
    }

    private static bool IsConstraint(double value) =>
        !double.IsNaN(value) && value >= 0 && !double.IsNegativeInfinity(value);

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
