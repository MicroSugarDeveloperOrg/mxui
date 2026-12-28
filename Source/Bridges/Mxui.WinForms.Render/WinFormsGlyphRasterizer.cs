using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Gdi;

namespace MicroSugar.Mxui.WinForms.Rendering;

public sealed partial class WinFormsRenderSurfaceHost
{
    /// <summary>Creates a thread-bound platform glyph rasterizer with multiline and stroke support.
    /// The caller must dispose the returned rasterizer on its creating thread.</summary>
    public static IDrawingGlyphRasterizer CreateGlyphRasterizer() => new WinFormsGlyphRasterizer();
}

// Only native glyph coverage is CPU rasterized; shapes, effects and frames stay GPU.
internal sealed class WinFormsGlyphRasterizer : IMultilineDrawingGlyphRasterizer, IDrawingGlyphLayoutValidator, IDrawingGlyphStrokeRasterizer, IDrawingColorGlyphRasterizer, Typography.IFontCoverageSource, IDisposable
{
    Typography.IFontCoverage Typography.IFontCoverageSource.FontCoverage => WinFormsDrawingSession.DetachedCoverage;
    private readonly Bitmap _metricsBitmap = new(1, 1, PixelFormat.Format32bppArgb);
    private readonly Graphics _metrics;
    internal WinFormsGlyphRasterizer()
    {
        try { _metrics = Graphics.FromImage(_metricsBitmap); _metrics.PageUnit = GraphicsUnit.Pixel; }
        catch { _metricsBitmap.Dispose(); throw; }
    }
    private static GdiTextLayout Native(TextLayout layout) => layout as GdiTextLayout ?? throw new ArgumentException("The layout belongs to another text backend.");
    public TextLayout Create(TextLayoutRequest request, object owner, long generation)
    {
        var layout = WinFormsDrawingSession.CreateLayout(_metrics, request, owner, generation);
        return owner is SurfaceLayoutLifetime { Info: { } info } surface
            ? layout.BindGeometry(surface.Scope, _metrics, info.ScaleX, info.ScaleY) : layout;
    }

    public Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation)
        => GetCaretBounds(layout, new TextCaretPosition(position), owner, generation);

    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position, object owner, long generation)
        => Native(layout).GetCaretBounds(_metrics, owner, generation, position);

    public int HitTestTextPosition(TextLayout layout, MicroSugar.Mxui.Point point, object owner, long generation)
        => HitTestText(layout, point, owner, generation).Position.TextPosition;

    public TextHitTestResult HitTestText(TextLayout layout, MicroSugar.Mxui.Point point, object owner, long generation)
        => Native(layout).HitTestText(_metrics, owner, generation, point);

    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation)
        => Native(layout).GetTextRangeBounds(_metrics, owner, generation, start, length);

    public void ValidateTextLayout(TextLayout layout, object owner, long generation)
    {
        Native(layout).ValidateContext(owner, generation);
    }

    public bool HasColorGlyphs(TextLayout layout) => false;
    public DrawingImage Rasterize(TextLayout layout, Rect region, double x, double y, object owner, long generation)
        => RasterizeCore(layout, region, x, y, owner, generation, null, null);

    public DrawingImage RasterizeStroke(TextLayout layout, Rect region, double x, double y, DrawingStrokeStyle style, object owner, long generation)
        => RasterizeCore(layout, region, x, y, owner, generation, style, null);

    public DrawingImage RasterizeColor(TextLayout layout, Rect region, double x, double y,
        Media.Color foreground, object owner, long generation)
        => RasterizeCore(layout, region, x, y, owner, generation, null, foreground);

    private DrawingImage RasterizeCore(TextLayout layout, Rect region, double x, double y, object owner, long generation,
        DrawingStrokeStyle? stroke, Media.Color? foreground)
    {
        ValidateTextLayout(layout, owner, generation);
        var w = region.Width * x; var h = region.Height * y;
        if (!double.IsFinite(w) || !double.IsFinite(h) || w <= 0 || h <= 0 || w > 1024 + 1e-7 || h > 1024 + 1e-7)
            throw new ArgumentOutOfRangeException(nameof(region));
        var width = Math.Min(1024, checked((int)Math.Ceiling(w))); var height = Math.Min(1024, checked((int)Math.Ceiling(h)));
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(System.Drawing.Color.Transparent); graphics.PageUnit = GraphicsUnit.Pixel;
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            graphics.ScaleTransform((float)x, (float)y); graphics.TranslateTransform((float)-region.X, (float)-region.Y);
            Native(layout).Draw(graphics, owner, generation, 0, 0, System.Drawing.Color.White, stroke);
        }
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[checked(width * height * 4)];
            for (var row = 0; row < height; row++) Marshal.Copy(data.Scan0 + row * data.Stride, bytes, row * width * 4, width * 4);
            for (var i = 0; i < bytes.Length; i += 4) bytes[i] = bytes[i + 1] = bytes[i + 2] = 255;
            return DrawingImage.FromRgba32(width, height, bytes);
        }
        finally { bitmap.UnlockBits(data); }
    }
    public void Dispose() { _metrics.Dispose(); _metricsBitmap.Dispose(); }
}
