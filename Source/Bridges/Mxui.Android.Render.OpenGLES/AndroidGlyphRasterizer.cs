using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.OpenGLES;
using ABitmap = global::Android.Graphics.Bitmap;
using ACanvas = global::Android.Graphics.Canvas;

namespace MicroSugar.Mxui.Android.Rendering.OpenGLES;

// Reuse Android's shaping, bidi and caret contracts. Only bounded text tiles
// are rasterized. Shapes, scenes, controls and effects stay on GLES.
internal sealed class AndroidGlyphRasterizer : global::MicroSugar.Mxui.Typography.IFontCoverageSource, IOpenGlTextRasterizer, IOpenGlColorTextRasterizer, IMultilineDrawingGlyphRasterizer, IDrawingGlyphLayoutValidator, IDrawingGlyphStrokeRasterizer
{
    global::MicroSugar.Mxui.Typography.IFontCoverage global::MicroSugar.Mxui.Typography.IFontCoverageSource.FontCoverage => AndroidDrawingSession.DetachedCoverage;

    public TextLayout Create(TextLayoutRequest request, object owner, long generation)
        => AndroidTextLayout.Create(request, owner, generation);
    private static AndroidTextLayout Native(TextLayout layout)
        => layout as AndroidTextLayout ?? throw new ArgumentException("Expected an Android text layout.", nameof(layout));
    public Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation)
        => Native(layout).GetCaretBounds(owner, generation, position);
    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position, object owner, long generation)
        => Native(layout).GetCaretBounds(owner, generation, position);
    public int HitTestTextPosition(TextLayout layout, Point point, object owner, long generation)
        => Native(layout).HitTestTextPosition(owner, generation, point);
    public TextHitTestResult HitTestText(TextLayout layout, Point point, object owner, long generation)
        => Native(layout).HitTestText(owner, generation, point);
    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation)
        => Native(layout).GetTextRangeBounds(owner, generation, start, length);
    public void ValidateTextLayout(TextLayout layout, object owner, long generation) => Native(layout).ValidateContext(owner, generation);
    public DrawingImage Rasterize(TextLayout layout, Rect region, double scaleX, double scaleY, object owner, long generation)
        => RasterizeCore(layout, region, scaleX, scaleY, owner, generation, null, null, false, out _);
    public DrawingImage RasterizeColor(TextLayout layout, Rect region, double scaleX, double scaleY, object owner, long generation, Color foreground)
        => RasterizeCore(layout, region, scaleX, scaleY, owner, generation, null, foreground, false, out _);
    public DrawingImage RasterizeTile(TextLayout layout, Rect region, double scaleX, double scaleY,
        object owner, long generation, Color foreground, out bool hasColorInk)
        => RasterizeCore(layout, region, scaleX, scaleY, owner, generation, null, foreground, true, out hasColorInk);
    public DrawingImage RasterizeStroke(TextLayout layout, Rect region, double scaleX, double scaleY, DrawingStrokeStyle style, object owner, long generation)
        => RasterizeCore(layout, region, scaleX, scaleY, owner, generation, style, null, false, out _);
    private DrawingImage RasterizeCore(TextLayout layout, Rect region, double scaleX, double scaleY, object owner,
        long generation, DrawingStrokeStyle? stroke, Color? foreground, bool classify, out bool hasColorInk)
    {
        ValidateTextLayout(layout, owner, generation);
        var width = checked((int)Math.Ceiling(region.Width * scaleX));
        var height = checked((int)Math.Ceiling(region.Height * scaleY));
        if (width <= 0 || height <= 0 || width > 1024 || height > 1024)
            throw new ArgumentOutOfRangeException(nameof(region), "Glyph tiles must fit 1024 by 1024 physical pixels.");
        using var bitmap = ABitmap.CreateBitmap(width, height, ABitmap.Config.Argb8888!)
            ?? throw new InvalidOperationException("Android glyph bitmap allocation failed.");
        using var canvas = new ACanvas(bitmap);
        canvas.Scale((float)scaleX, (float)scaleY);
        canvas.Translate((float)-region.X, (float)-region.Y);
        var nativeLayout = Native(layout);
        var argb = new int[checked(width * height)];
        var rgba = new byte[checked(argb.Length * 4)];
        var requested = foreground ?? Colors.White;
        var rasterInk = classify ? Colors.White : requested;
        DrawAndRead(rasterInk);

        hasColorInk = foreground is not null;
        if (classify)
        {
            hasColorInk = ContainsIntrinsicInk(argb, white: true, out var visible);
            // Antialiasing arbitrary RGB ink changes its edge values. Use
            // white and black probes so RGB quantization cannot split masks.
            if (visible && !hasColorInk)
            {
                CopyPixels(preserveColor: false);
                rasterInk = Colors.Black;
                bitmap.EraseColor(global::Android.Graphics.Color.Transparent);
                DrawAndRead(rasterInk);
                hasColorInk = ContainsIntrinsicInk(argb, white: false, out _);
                if (!hasColorInk) return DrawingImage.FromOwnedRgba32(width, height, rgba);
            }
            if (hasColorInk && rasterInk != requested)
            {
                bitmap.EraseColor(global::Android.Graphics.Color.Transparent);
                DrawAndRead(requested);
            }
        }

        CopyPixels(hasColorInk);

        return DrawingImage.FromOwnedRgba32(width, height, rgba);

        void DrawAndRead(Color ink)
        {
            nativeLayout.Draw(canvas, owner, generation, Point.Zero, ink, stroke);
            bitmap.GetPixels(argb, 0, width, 0, 0, width, height);
        }

        void CopyPixels(bool preserveColor)
        {
            for (var index = 0; index < argb.Length; index++)
            {
                var pixel = (uint)argb[index];
                var offset = index * 4;
                rgba[offset] = preserveColor ? (byte)(pixel >> 16) : (byte)255;
                rgba[offset + 1] = preserveColor ? (byte)(pixel >> 8) : (byte)255;
                rgba[offset + 2] = preserveColor ? (byte)pixel : (byte)255;
                rgba[offset + 3] = (byte)(pixel >> 24);
            }
        }
    }

    private static bool ContainsIntrinsicInk(ReadOnlySpan<int> pixels, bool white, out bool visible)
    {
        visible = false;
        var expectedRgb = white ? 0x00ffffffu : 0u;
        foreach (var value in pixels)
        {
            var pixel = (uint)value;
            var alpha = (int)(pixel >> 24);
            if (alpha == 0) continue;
            visible = true;
            if ((pixel & 0x00ffffffu) == expectedRgb) continue;
            var expected = white ? alpha : 0;
            if (Premultiply((byte)(pixel >> 16), alpha) != expected ||
                Premultiply((byte)(pixel >> 8), alpha) != expected ||
                Premultiply((byte)pixel, alpha) != expected)
                return true;
        }
        return false;

        static int Premultiply(byte channel, int alpha) => (channel * alpha + 127) / 255;
    }
}
