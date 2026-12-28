namespace MicroSugar.Mxui.Rendering;

/// <summary>Native shaping and bounded white glyph coverage for optional GPU
/// backends. No scene, shape or effect rasterization is permitted here.</summary>
public interface IDrawingGlyphRasterizer
{
    TextLayout Create(TextLayoutRequest request, object owner, long generation);
    DrawingImage Rasterize(TextLayout layout, Rect region, double scaleX, double scaleY, object owner, long generation);
    Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation);
    int HitTestTextPosition(TextLayout layout, Point point, object owner, long generation);
    IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation);
}

/// <summary>Optional native color glyphs in bounded RGBA tiles. The opaque
/// foreground colors monochrome glyphs in the same tile.</summary>
public interface IDrawingColorGlyphRasterizer
{
    bool HasColorGlyphs(TextLayout layout);
    DrawingImage RasterizeColor(TextLayout layout, Rect region, double scaleX, double scaleY,
        Media.Color foreground, object owner, long generation);
}

/// <summary>Optional ownership validation for drawing, independent of caret/range
/// geometry. Implementations check backend, host, generation, thread and disposal,
/// and must accept drawable trimmed or partially visible layouts. Legacy providers
/// without this interface retain the empty-range validation path.</summary>
public interface IDrawingGlyphLayoutValidator
{
    void ValidateTextLayout(TextLayout layout, object owner, long generation);
}

/// <summary>Optional multiline geometry from the same native layout used for glyph coverage.</summary>
public interface IMultilineDrawingGlyphRasterizer : IDrawingGlyphRasterizer
{
    Rect GetCaretBounds(TextLayout layout, TextCaretPosition position, object owner, long generation);
    TextHitTestResult HitTestText(TextLayout layout, Point point, object owner, long generation);
}
