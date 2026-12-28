using CoreGraphics;
using MicroSugar.Mxui.Media;
using System.Runtime.InteropServices;
#if MXUI_METAL_IOS
using NativeLayout = MicroSugar.Mxui.iOS.Rendering.AppleTextLayout;
#else
using NativeLayout = MicroSugar.Mxui.macOS.Rendering.AppleTextLayout;
#endif

namespace MicroSugar.Mxui.Rendering.Metal;

// Only bounded glyph coverage tiles are rasterized on CPU; never a scene/frame.
internal sealed class AppleMetalGlyphRasterizer : IMultilineDrawingGlyphRasterizer, IDrawingGlyphLayoutValidator, IDrawingGlyphStrokeRasterizer, IDrawingColorGlyphRasterizer, Typography.IFontCoverageSource
{
    Typography.IFontCoverage Typography.IFontCoverageSource.FontCoverage => NativeLayout.Coverage;
    public TextLayout Create(TextLayoutRequest request, object owner, long generation) => NativeLayout.Create(request, owner, generation);
    private static NativeLayout Native(TextLayout layout) => layout as NativeLayout ?? throw new ArgumentException("The layout belongs to another text backend.");
    public Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation) => Native(layout).GetCaretBounds(owner, generation, position);
    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position, object owner, long generation) => Native(layout).GetCaretBounds(owner, generation, position);
    public int HitTestTextPosition(TextLayout layout, Point point, object owner, long generation) => Native(layout).HitTestTextPosition(owner, generation, point);
    public TextHitTestResult HitTestText(TextLayout layout, Point point, object owner, long generation) => Native(layout).HitTestText(owner, generation, point);
    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation) => Native(layout).GetTextRangeBounds(owner, generation, start, length);
    public void ValidateTextLayout(TextLayout layout, object owner, long generation) => Native(layout).ValidateContext(owner, generation);
    public DrawingImage Rasterize(TextLayout layout, Rect region, double x, double y, object owner, long generation)
        => RasterizeCore(layout, region, x, y, owner, generation, null, null);
    public bool HasColorGlyphs(TextLayout layout) => Native(layout).HasColorGlyphs;
    public DrawingImage RasterizeColor(TextLayout layout, Rect region, double x, double y,
        Color foreground, object owner, long generation)
        => RasterizeCore(layout, region, x, y, owner, generation, null, foreground);
    public DrawingImage RasterizeStroke(TextLayout layout, Rect region, double x, double y, DrawingStrokeStyle style, object owner, long generation)
        => RasterizeCore(layout, region, x, y, owner, generation, style, null);

    // Metal copies the native premultiplied pixels before the bitmap is disposed.
    // The generic stroke wrapper still uses the DrawingImage rasterizer contract.
    internal static CGBitmapContext? RasterizeNativeTile(TextLayout layout, Rect region, double x, double y,
        object owner, long generation, Color? foreground)
        => layout is NativeLayout native ? RenderTile(native, region, x, y, owner, generation, null, foreground) : null;

    private DrawingImage RasterizeCore(TextLayout layout, Rect region, double x, double y,
        object owner, long generation, DrawingStrokeStyle? stroke, Color? foreground)
    {
        using var context = RenderTile(Native(layout), region, x, y, owner, generation, stroke, foreground);
        var width = checked((int)context.Width);
        var height = checked((int)context.Height);
        var bytes = new byte[checked(width * height * 4)];
        Marshal.Copy(context.Data, bytes, 0, bytes.Length);
        if (foreground is null)
        {
            for (var i = 0; i < bytes.Length; i += 4) bytes[i] = bytes[i + 1] = bytes[i + 2] = 255;
        }
        else
        {
            // CoreGraphics emits premultiplied RGBA. DrawingImage stores straight RGBA.
            for (var i = 0; i < bytes.Length; i += 4)
            {
                var alpha = bytes[i + 3];
                if (alpha is 0 or 255) continue;
                bytes[i] = Unpremultiply(bytes[i], alpha);
                bytes[i + 1] = Unpremultiply(bytes[i + 1], alpha);
                bytes[i + 2] = Unpremultiply(bytes[i + 2], alpha);
            }
        }
        return DrawingImage.FromOwnedRgba32(width, height, bytes);
    }

    private static CGBitmapContext RenderTile(NativeLayout layout, Rect region, double x, double y, object owner,
        long generation, DrawingStrokeStyle? stroke, Color? foreground)
    {
        layout.ValidateContext(owner, generation);
        var w = region.Width * x;
        var h = region.Height * y;
        if (!double.IsFinite(w) || !double.IsFinite(h) || w <= 0 || h <= 0 || w > 1024 + 1e-7 || h > 1024 + 1e-7)
            throw new ArgumentOutOfRangeException(nameof(region));
        var width = Math.Min(1024, checked((int)Math.Ceiling(w)));
        var height = Math.Min(1024, checked((int)Math.Ceiling(h)));
        using var color = CGColorSpace.CreateSrgb();
        var context = new CGBitmapContext(nint.Zero, width, height, 8, width * 4, color, CGImageAlphaInfo.PremultipliedLast);
        try
        {
            if (context.Data == nint.Zero) throw new InvalidOperationException("CoreGraphics glyph tile allocation failed.");
            context.ClearRect(new CGRect(0, 0, width, height));
            context.TranslateCTM(0, height);
            context.ScaleCTM((nfloat)x, (nfloat)(-y));
            context.TranslateCTM((nfloat)(-region.X), (nfloat)(-region.Y));
            layout.Draw(context, owner, generation, default, foreground ?? new(255, 255, 255, 255), stroke);
            return context;
        }
        catch { context.Dispose(); throw; }
    }

    private static byte Unpremultiply(byte channel, byte alpha)
        => (byte)Math.Min(255, (channel * 255 + alpha / 2) / alpha);
}
