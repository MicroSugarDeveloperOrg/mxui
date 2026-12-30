using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Win2D;

namespace MicroSugar.Mxui.WinUI.Rendering;

public sealed partial class WinUIRenderSurfaceHost
{
    /// <summary>Creates a thread-bound platform glyph rasterizer with multiline and stroke support.
    /// The caller must dispose the returned rasterizer on its creating thread.</summary>
    public static IDrawingGlyphRasterizer CreateGlyphRasterizer() => new WinUIGlyphRasterizer();
}

// DirectWrite layout stays native. Only bounded glyph coverage tiles are read
// from Win2D, never scene/effect frames, before uploading to the independent GL device.
internal sealed class WinUIGlyphRasterizer : IMultilineDrawingGlyphRasterizer, IDrawingGlyphLayoutValidator, IDrawingGlyphStrokeRasterizer, IDrawingColorGlyphRasterizer, Typography.IFontCoverageSource, IDisposable
{
    Typography.IFontCoverage Typography.IFontCoverageSource.FontCoverage => WinUIRenderSurfaceHost.DetachedCoverage;
    private readonly CanvasDevice _device = new(forceSoftwareRenderer: true);
    private CanvasRenderTarget? _target;
    private int _targetWidth, _targetHeight;
    private CanvasRenderTarget EnsureTarget(int width, int height)
    {
        if (_target is not null && width <= _targetWidth && height <= _targetHeight) return _target;
        var nextWidth = Math.Max(_targetWidth, width);
        var nextHeight = Math.Max(_targetHeight, height);
        var next = new CanvasRenderTarget(_device, nextWidth, nextHeight, 96);
        _target?.Dispose();
        _target = next;
        _targetWidth = nextWidth;
        _targetHeight = nextHeight;
        return next;
    }
    private static WinUITextLayout Native(TextLayout layout) => layout as WinUITextLayout ?? throw new ArgumentException("The layout belongs to another text backend.");
    public TextLayout Create(TextLayoutRequest request, object owner, long generation)
    {
        var layout = WinUITextLayout.Create(_device, request, owner, generation);
        return owner is SurfaceLayoutLifetime { Info: not null } surface ? layout.BindGeometry(surface.Scope) : layout;
    }
    public Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation) => Native(layout).GetCaretBounds(_device, owner, generation, position);
    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position, object owner, long generation) => Native(layout).GetCaretBounds(_device, owner, generation, position);
    public int HitTestTextPosition(TextLayout layout, Point point, object owner, long generation) => Native(layout).HitTestTextPosition(_device, owner, generation, point);
    public TextHitTestResult HitTestText(TextLayout layout, Point point, object owner, long generation) => Native(layout).HitTestText(_device, owner, generation, point);
    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation) => Native(layout).GetTextRangeBounds(_device, owner, generation, start, length);
    public void ValidateTextLayout(TextLayout layout, object owner, long generation) => Native(layout).ValidateContext(_device, owner, generation);
    public DrawingImage Rasterize(TextLayout layout, Rect region, double x, double y, object owner, long generation)
        => RasterizeCore(layout, region, x, y, owner, generation, null, null);

    public bool HasColorGlyphs(TextLayout layout) => Native(layout).HasColorGlyphs();

    public DrawingImage RasterizeColor(TextLayout layout, Rect region, double x, double y,
        Media.Color foreground, object owner, long generation)
        => RasterizeCore(layout, region, x, y, owner, generation, null, foreground);
    public DrawingImage RasterizeStroke(TextLayout layout, Rect region, double x, double y, DrawingStrokeStyle style, object owner, long generation)
        => RasterizeCore(layout, region, x, y, owner, generation, style, null);

    private DrawingImage RasterizeCore(TextLayout layout, Rect region, double x, double y, object owner, long generation,
        DrawingStrokeStyle? stroke, Media.Color? foreground)
    {
        ValidateTextLayout(layout, owner, generation);
        var w = region.Width * x; var h = region.Height * y;
        if (!double.IsFinite(w) || !double.IsFinite(h) || w <= 0 || h <= 0 || w > 1024 + 1e-7 || h > 1024 + 1e-7)
            throw new ArgumentOutOfRangeException(nameof(region));
        var width = Math.Min(1024, checked((int)Math.Ceiling(w))); var height = Math.Min(1024, checked((int)Math.Ceiling(h)));
        var target = EnsureTarget(width, height);
        using (var drawing = target.CreateDrawingSession())
        {
            drawing.Clear(Windows.UI.Color.FromArgb(0, 0, 0, 0)); drawing.TextAntialiasing = CanvasTextAntialiasing.Grayscale;
            drawing.Transform = Matrix3x2.CreateTranslation((float)-region.X, (float)-region.Y) * Matrix3x2.CreateScale((float)x, (float)y);
            var ink = foreground ?? new Media.Color(255, 255, 255, 255);
            Native(layout).DrawTo(drawing, _device, owner, generation, Point.Zero, ink, stroke);
        }
        var bytes = target.GetPixelBytes(0, 0, width, height);
        for (var i = 0; i < bytes.Length; i += 4)
        {
            if (foreground is null)
            {
                bytes[i] = bytes[i + 1] = bytes[i + 2] = 255;
                continue;
            }

            // Win2D stores premultiplied BGRA; cache uploads use straight RGBA.
            var alpha = bytes[i + 3];
            var blue = bytes[i];
            bytes[i] = Unpremultiply(bytes[i + 2], alpha);
            bytes[i + 1] = Unpremultiply(bytes[i + 1], alpha);
            bytes[i + 2] = Unpremultiply(blue, alpha);
        }
        return DrawingImage.FromRgba32(width, height, bytes);
    }
    private static byte Unpremultiply(byte channel, int alpha)
        => alpha == 0 ? (byte)0 : (byte)Math.Min(255, (channel * 255 + alpha / 2) / alpha);

    public void Dispose()
    {
        var target = _target; _target = null; _targetWidth = 0; _targetHeight = 0;
        try { target?.Dispose(); }
        finally { _device.Dispose(); }
    }
}
