using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Centered stroke of the same shaped glyphs used by DrawTextLayout.
/// Stroke ink may extend beyond the layout box; the enclosing drawing clip still applies.
/// No displaced fill copies, alternate text shaping or whole-scene raster fallback.</summary>
public interface ITextStrokeDrawingContext : ITextLayoutContext
{
    void StrokeTextLayout(TextLayout layout, Point origin, Color color, DrawingStrokeStyle style);
}

/// <summary>Stroke-only white glyph coverage for GPU text upload, never a rasterized SVG or scene.</summary>
public interface IDrawingGlyphStrokeRasterizer : IDrawingGlyphRasterizer
{
    DrawingImage RasterizeStroke(TextLayout layout, Rect region, double scaleX, double scaleY,
        DrawingStrokeStyle style, object owner, long generation);
}

public static class DrawingTextStroke
{
    public static double Padding(DrawingStrokeStyle style)
    {
        if (style is null) throw new ArgumentNullException(nameof(style));
        var padding = style.Width * .5 * (style.Join == DrawingLineJoin.Miter ? style.MiterLimit : 1) + 1;
        if (double.IsNaN(padding) || double.IsInfinity(padding) || padding > 2048) throw new ArgumentOutOfRangeException(nameof(style), "Text stroke exceeds its extent budget.");
        return padding;
    }
}
