using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.OpenGL;

#if MXUI_GTK4_GL
using PlatformSession = MicroSugar.Mxui.GTK4.Rendering.Gtk4DrawingSession;
using NativeTextLayout = MicroSugar.Mxui.GTK4.Rendering.Gtk4TextLayout;
namespace MicroSugar.Mxui.GTK4.Rendering.OpenGL;
#else
using PlatformSession = MicroSugar.Mxui.GTK.Rendering.GtkDrawingSession;
using NativeTextLayout = MicroSugar.Mxui.GTK.Rendering.GtkTextLayout;
namespace MicroSugar.Mxui.GTK.Rendering.OpenGL;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;
#endif

// Cairo is used only for Pango measurement and bounded glyph tiles.
// Geometry, clipping, full frames, opacity and effects remain native GL draws.
internal sealed class GtkGlyphRasterizer : global::MicroSugar.Mxui.Typography.IFontCoverageSource, IOpenGlTextRasterizer, IMultilineDrawingGlyphRasterizer, IDrawingGlyphLayoutValidator, IDrawingGlyphStrokeRasterizer, IDrawingColorGlyphRasterizer, IDisposable
{
    global::MicroSugar.Mxui.Typography.IFontCoverage global::MicroSugar.Mxui.Typography.IFontCoverageSource.FontCoverage => PlatformSession.DetachedCoverage;

    private readonly Cairo.ImageSurface _measure = new(Cairo.Format.Argb32, 1, 1);
    private readonly Cairo.Context _context;
    internal GtkGlyphRasterizer() => _context = new(_measure);
    public TextLayout Create(TextLayoutRequest request, object owner, long generation)
        => NativeTextLayout.Create(_context, request, owner, generation);
    private static NativeTextLayout Native(TextLayout layout)
        => layout as NativeTextLayout ?? throw new ArgumentException("The layout belongs to a different drawing backend.", nameof(layout));
    public void ValidateTextLayout(TextLayout layout, object owner, long generation) => Native(layout).ValidateContext(owner, generation);
    public bool HasColorGlyphs(TextLayout layout) => Native(layout).HasColorGlyphs();
    public DrawingImage Rasterize(TextLayout layout, Rect region, double scaleX, double scaleY, object owner, long generation)
        => RasterizeCore(layout, region, scaleX, scaleY, owner, generation, null);
    public DrawingImage RasterizeColor(TextLayout layout, Rect region, double scaleX, double scaleY, Color foreground, object owner, long generation)
        => RasterizeCore(layout, region, scaleX, scaleY, owner, generation, null, foreground);
    public DrawingImage RasterizeStroke(TextLayout layout, Rect region, double scaleX, double scaleY, DrawingStrokeStyle style, object owner, long generation)
        => RasterizeCore(layout, region, scaleX, scaleY, owner, generation, style);
    private DrawingImage RasterizeCore(TextLayout layout, Rect region, double scaleX, double scaleY, object owner, long generation,
        DrawingStrokeStyle? stroke, Color? foreground = null)
    {
        ValidateTextLayout(layout, owner, generation);
        var physicalWidth = region.Width * scaleX; var physicalHeight = region.Height * scaleY;
        // A logical 1024 / scale tile can multiply back just above 1024 at
        // fractional DPI. Accept floating-point roundoff, never a larger tile.
        if (!double.IsFinite(physicalWidth) || !double.IsFinite(physicalHeight) || physicalWidth > 1024 + 1e-7 || physicalHeight > 1024 + 1e-7)
            throw new InvalidOperationException("Glyph tile exceeds its pixel budget.");
        var width = checked((int)Math.Ceiling(Math.Min(1024, physicalWidth))); var height = checked((int)Math.Ceiling(Math.Min(1024, physicalHeight)));
        if (width <= 0 || height <= 0 || width > 1024 || height > 1024) throw new InvalidOperationException("Glyph tile exceeds its pixel budget.");
        using var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, width, height);
        using (var context = new Cairo.Context(surface))
        {
            context.Scale(scaleX, scaleY); context.Translate(-region.X, -region.Y);
            Native(layout).Draw(context, owner, generation, new Point(0, 0), foreground ?? Colors.White, stroke);
        }
        surface.Flush();
#if MXUI_GTK4_GL
        var data = surface.GetData(); var stride = surface.Stride;
#else
        var data = surface.Data; var stride = surface.Stride;
#endif
        var rgba = new byte[checked(width * height * 4)];
        var littleEndian = BitConverter.IsLittleEndian;
        var red = littleEndian ? 2 : 1;
        var green = littleEndian ? 1 : 2;
        var blue = littleEndian ? 0 : 3;
        var alpha = littleEndian ? 3 : 0;
        for (var y = 0; y < height; y++) for (var x = 0; x < width; x++)
        {
            var source = y * stride + x * 4; var target = (y * width + x) * 4;
            var coverage = data[source + alpha];
            if (foreground.HasValue)
            {
                // Cairo stores native-endian premultiplied ARGB32. The GL tile accepts straight RGBA.
                rgba[target] = Straight(data[source + red], coverage);
                rgba[target + 1] = Straight(data[source + green], coverage);
                rgba[target + 2] = Straight(data[source + blue], coverage);
            }
            else rgba[target] = rgba[target + 1] = rgba[target + 2] = 255;
            rgba[target + 3] = coverage;
        }
        return DrawingImage.FromOwnedRgba32(width, height, rgba);
    }
    private static byte Straight(byte channel, byte alpha)
        => alpha == 0 ? (byte)0 : (byte)Math.Min(255, (channel * 255 + alpha / 2) / alpha);
    public Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation) => Native(layout).GetCaretBounds(owner, generation, position);
    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position, object owner, long generation) => Native(layout).GetCaretBounds(owner, generation, position);
    public int HitTestTextPosition(TextLayout layout, Point point, object owner, long generation) => Native(layout).HitTestTextPosition(owner, generation, point);
    public TextHitTestResult HitTestText(TextLayout layout, Point point, object owner, long generation) => Native(layout).HitTestText(owner, generation, point);
    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation) => Native(layout).GetTextRangeBounds(owner, generation, start, length);
    public void Dispose()
    {
        _context.Dispose();
        _measure.Dispose();
    }
}
