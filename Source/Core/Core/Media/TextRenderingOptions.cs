namespace MicroSugar.Mxui.Media;

/// <summary>Glyph edge rendering (standard TextRenderingMode).</summary>
public enum TextRenderingMode
{
    /// <summary>The backend default (grayscale antialiasing).</summary>
    Unspecified,
    /// <summary>Subpixel (LCD) antialiasing where the backend and target support it; grayscale otherwise.</summary>
    SubpixelAntialias,
    /// <summary>Grayscale antialiasing.</summary>
    Antialias,
    /// <summary>No glyph antialiasing (bilevel glyphs).</summary>
    Alias
}

/// <summary>Glyph outline hinting (standard TextHintingMode).</summary>
public enum TextHintingMode
{
    /// <summary>The backend default.</summary>
    Unspecified,
    /// <summary>Unhinted outlines.</summary>
    None,
    /// <summary>Light (vertical-only) hinting.</summary>
    Light,
    /// <summary>Full hinting.</summary>
    Strong
}

/// <summary>Whether text baselines snap to whole device pixels (standard BaselinePixelAlignment).</summary>
public enum BaselinePixelAlignment
{
    /// <summary>The backend default (aligned).</summary>
    Unspecified,
    /// <summary>Baselines snap to whole device pixels.</summary>
    Aligned,
    /// <summary>Baselines and glyph positions keep subpixel offsets (smooth animation and scaling).</summary>
    Unaligned
}

/// <summary>Text rendering options applied to later text draws (standard TextOptions).</summary>
public readonly record struct DrawingTextOptions(TextRenderingMode Rendering, TextHintingMode Hinting, BaselinePixelAlignment Baseline)
{
    public bool IsDefault => Rendering == TextRenderingMode.Unspecified && Hinting == TextHintingMode.Unspecified && Baseline == BaselinePixelAlignment.Unspecified;
    public void Validate()
    {
        if (Rendering is < TextRenderingMode.Unspecified or > TextRenderingMode.Alias) throw new ArgumentOutOfRangeException(nameof(Rendering));
        if (Hinting is < TextHintingMode.Unspecified or > TextHintingMode.Strong) throw new ArgumentOutOfRangeException(nameof(Hinting));
        if (Baseline is < BaselinePixelAlignment.Unspecified or > BaselinePixelAlignment.Unaligned) throw new ArgumentOutOfRangeException(nameof(Baseline));
    }
}
