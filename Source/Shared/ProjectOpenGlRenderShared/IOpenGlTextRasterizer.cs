using MicroSugar.Mxui.Media;

#if MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif

/// <summary>Platform text shaping and glyph-only rasterization. The GL backend
/// never asks this adapter to draw a scene, shape, control or effect bitmap.</summary>
public interface IOpenGlTextRasterizer : IDrawingGlyphRasterizer
{
    new TextLayout Create(TextLayoutRequest request, object owner, long generation);
    new DrawingImage Rasterize(TextLayout layout, Rect region, double scaleX, double scaleY, object owner, long generation);
    new Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation);
    new int HitTestTextPosition(TextLayout layout, Point point, object owner, long generation);
    new IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation);
}

/// <summary>Rasterizes a bounded glyph tile with native color ink and resolved foreground.</summary>
public interface IOpenGlColorTextRasterizer
{
    DrawingImage RasterizeColor(TextLayout layout, Rect region, double scaleX, double scaleY,
        object owner, long generation, Color foreground);

    /// <summary>Returns native color ink or a white alpha mask that can be reused across foregrounds.</summary>
    DrawingImage RasterizeTile(TextLayout layout, Rect region, double scaleX, double scaleY,
        object owner, long generation, Color foreground, out bool hasColorInk)
    {
        hasColorInk = true;
        return RasterizeColor(layout, region, scaleX, scaleY, owner, generation, foreground);
    }
}
