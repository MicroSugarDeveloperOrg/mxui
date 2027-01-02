using System.Buffers;
using MicroSugar.Mxui.Rendering.OpenGLES;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.HarmonyOS.Rendering.OpenGLES;

/// <summary>
/// Injectable OH_Drawing typography and bitmap rasterization operations enabling
/// offline unit testing of tile bounds, color-glyph dual probes, and layout lifetimes.
/// </summary>
internal interface IOhosGlyphRasterOps
{
    TextLayout CreateLayout(TextLayoutRequest request, object owner, long generation);
    void Validate(TextLayout layout, object owner, long generation);
    bool RasterizeToArgb(TextLayout layout, Rect region, double scaleX, double scaleY, int width, int height, Color ink, Span<int> argbOut);
    bool RasterizeStrokeToArgb(TextLayout layout, Rect region, double scaleX, double scaleY, int width, int height, DrawingStrokeStyle style, Span<int> argbOut);
}

/// <summary>OH_Drawing uses the same paragraph shaping and geometry on CPU and GPU.</summary>
internal sealed unsafe class OhosGlyphRasterizer : IMultilineDrawingGlyphRasterizer, IDrawingGlyphLayoutValidator, IOpenGlColorTextRasterizer, IDrawingGlyphStrokeRasterizer, IFontCoverageSource
{
    IFontCoverage? IFontCoverageSource.FontCoverage => OhosFonts.Coverage;

    public const int MaxTilePixels = 1024;
    private readonly IOhosGlyphRasterOps _ops;

    public OhosGlyphRasterizer()
        : this(NativeOhosGlyphRasterOps.Instance)
    {
    }

    internal OhosGlyphRasterizer(IOhosGlyphRasterOps ops)
    {
        _ops = ops ?? throw new ArgumentNullException(nameof(ops));
    }

    public TextLayout Create(TextLayoutRequest request, object owner, long generation)
        => _ops.CreateLayout(request ?? throw new ArgumentNullException(nameof(request)), owner, generation);

    public void ValidateTextLayout(TextLayout layout, object owner, long generation)
        => _ops.Validate(layout, owner, generation);

    private static OhosSoftwareTextLayout NativeLayout(TextLayout layout)
        => layout as OhosSoftwareTextLayout ?? throw new ArgumentException("Foreign layout.", nameof(layout));

    private ITextGeometry Geometry(TextLayout layout, object owner, long generation)
    {
        ValidateTextLayout(layout, owner, generation);
        return layout.TryGetGeometry(out var geometry) && geometry is not null
            ? geometry : throw new NotSupportedException("The layout has no text geometry.");
    }

    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position, object owner, long generation)
        => Geometry(layout, owner, generation).HitTestTextPosition(position);

    public TextHitTestResult HitTestText(TextLayout layout, Point point, object owner, long generation)
        => Geometry(layout, owner, generation).HitTestPoint(point);

    public Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation)
        => GetCaretBounds(layout, new TextCaretPosition(position), owner, generation);

    public int HitTestTextPosition(TextLayout layout, Point point, object owner, long generation)
        => HitTestText(layout, point, owner, generation).Position.TextPosition;

    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation)
        => Geometry(layout, owner, generation).HitTestTextRange(start, length);

    public DrawingImage RasterizeColor(TextLayout layout, Rect region, double scaleX, double scaleY,
        object owner, long generation, Color foreground)
        => RasterizeTile(layout, region, scaleX, scaleY, owner, generation, foreground, out _);

    public DrawingImage Rasterize(TextLayout layout, Rect region, double scaleX, double scaleY, object owner, long generation)
        => RasterizeTile(layout, region, scaleX, scaleY, owner, generation, Colors.White, out _);

    public DrawingImage RasterizeStroke(TextLayout layout, Rect region, double scaleX, double scaleY,
        DrawingStrokeStyle style, object owner, long generation)
    {
        ValidateTextLayout(layout, owner, generation);
        int width = checked((int)Math.Ceiling(region.Width * scaleX));
        int height = checked((int)Math.Ceiling(region.Height * scaleY));
        if (width <= 0 || height <= 0 || width > MaxTilePixels || height > MaxTilePixels)
            throw new ArgumentOutOfRangeException(nameof(region), $"Glyph tiles must fit {MaxTilePixels} by {MaxTilePixels} physical pixels.");

        int pixelCount = checked(width * height);
        int[] rentedArgb = ArrayPool<int>.Shared.Rent(pixelCount);
        try
        {
            Span<int> argb = rentedArgb.AsSpan(0, pixelCount);
            argb.Clear();
            if (!_ops.RasterizeStrokeToArgb(layout, region, scaleX, scaleY, width, height, style, argb))
                throw new InvalidOperationException("OH_Drawing glyph stroke rasterization failed.");

            var rgba = new byte[checked(pixelCount * 4)];
            CopyPixels(argb, rgba, preserveColor: false);
            return DrawingImage.FromOwnedRgba32(width, height, rgba);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(rentedArgb);
        }
    }

    public DrawingImage RasterizeTile(
        TextLayout layout,
        Rect region,
        double scaleX,
        double scaleY,
        object owner,
        long generation,
        Color foreground,
        out bool hasColorInk)
    {
        ValidateTextLayout(layout, owner, generation);
        int width = checked((int)Math.Ceiling(region.Width * scaleX));
        int height = checked((int)Math.Ceiling(region.Height * scaleY));
        if (width <= 0 || height <= 0 || width > MaxTilePixels || height > MaxTilePixels)
            throw new ArgumentOutOfRangeException(nameof(region), $"Glyph tiles must fit {MaxTilePixels} by {MaxTilePixels} physical pixels.");

        int pixelCount = checked(width * height);
        int[] rentedArgb = ArrayPool<int>.Shared.Rent(pixelCount);
        try
        {
            Span<int> argb = rentedArgb.AsSpan(0, pixelCount);
            argb.Clear();
            var rgba = new byte[checked(pixelCount * 4)];

            if (!_ops.RasterizeToArgb(layout, region, scaleX, scaleY, width, height, Colors.White, argb))
                throw new InvalidOperationException("OH_Drawing glyph bitmap rasterization failed.");

            hasColorInk = ContainsIntrinsicInk(argb, white: true, out bool visible);
            if (visible && !hasColorInk)
            {
                CopyPixels(argb, rgba, preserveColor: false);
                argb.Clear();
                if (!_ops.RasterizeToArgb(layout, region, scaleX, scaleY, width, height, Colors.Black, argb))
                    throw new InvalidOperationException("OH_Drawing glyph black-probe rasterization failed.");

                hasColorInk = ContainsIntrinsicInk(argb, white: false, out _);
                if (!hasColorInk)
                    return DrawingImage.FromOwnedRgba32(width, height, rgba);
            }

            if (hasColorInk && foreground != Colors.White)
            {
                argb.Clear();
                if (!_ops.RasterizeToArgb(layout, region, scaleX, scaleY, width, height, foreground, argb))
                    throw new InvalidOperationException("OH_Drawing color glyph rasterization failed.");
            }

            CopyPixels(argb, rgba, preserveColor: hasColorInk);
            return DrawingImage.FromOwnedRgba32(width, height, rgba);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(rentedArgb);
        }
    }

    private static void CopyPixels(ReadOnlySpan<int> argb, Span<byte> rgba, bool preserveColor)
    {
        for (int i = 0; i < argb.Length; i++)
        {
            uint pixel = (uint)argb[i];
            int o = i * 4;
            int alpha = (byte)(pixel >> 24);
            // OH_Drawing BGRA is premultiplied, DrawingImage expects straight RGBA.
            rgba[o] = preserveColor ? Straight((byte)(pixel >> 16), alpha) : (byte)255;
            rgba[o + 1] = preserveColor ? Straight((byte)(pixel >> 8), alpha) : (byte)255;
            rgba[o + 2] = preserveColor ? Straight((byte)pixel, alpha) : (byte)255;
            rgba[o + 3] = (byte)alpha;
        }

        static byte Straight(byte channel, int alpha)
            => alpha == 0 ? (byte)0 : (byte)Math.Min(255, (channel * 255 + alpha / 2) / alpha);
    }

    internal static bool ContainsIntrinsicInk(ReadOnlySpan<int> pixels, bool white, out bool visible)
    {
        visible = false;
        foreach (int value in pixels)
        {
            uint pixel = (uint)value;
            uint alpha = pixel >> 24;
            if (alpha == 0) continue;
            visible = true;
            if ((pixel & 0x00ffffffu) != (white ? alpha * 0x010101u : 0u)) return true;
        }
        return false;
    }

    private sealed class NativeOhosGlyphRasterOps : IOhosGlyphRasterOps
    {
        public static readonly NativeOhosGlyphRasterOps Instance = new();

        public TextLayout CreateLayout(TextLayoutRequest request, object owner, long generation)
        {
            if (owner is not OhosTextCache cache || cache.Generation != generation)
                throw new InvalidOperationException("Obsolete HarmonyOS glyph surface.");
            return OhosSoftwareTextLayout.Create(cache, request, 0xffffffff);
        }

        public void Validate(TextLayout layout, object owner, long generation)
            => NativeLayout(layout).Validate(owner, generation);

        public bool RasterizeToArgb(TextLayout layout, Rect region, double scaleX, double scaleY, int width, int height, Color ink, Span<int> argbOut)
            => RasterizeCore(width, height, scaleX, scaleY, argbOut, canvas =>
            {
                uint color = ((uint)ink.A << 24) | ((uint)ink.R << 16) | ((uint)ink.G << 8) | ink.B;
                NativeLayout(layout).Paint(canvas, new Point(-region.X, -region.Y), color);
            });

        public bool RasterizeStrokeToArgb(TextLayout layout, Rect region, double scaleX, double scaleY, int width, int height, DrawingStrokeStyle style, Span<int> argbOut)
            => RasterizeCore(width, height, scaleX, scaleY, argbOut, canvas =>
                NativeLayout(layout).PaintStroke(canvas, new Point(-region.X, -region.Y), 0xffffffffu, style, default));

        private static bool RasterizeCore(int width, int height, double scaleX, double scaleY, Span<int> argbOut, Action<nint> draw)
        {
            nint bitmap = Native.Abi.OH_Drawing_BitmapCreate();
            if (bitmap == 0) return false;
            try
            {
                var format = new Native.OhosDrawingBitmapFormat
                {
                    ColorFormat = Native.OhosColorFormat.Bgra8888,
                    AlphaFormat = Native.OhosAlphaFormat.Premul,
                };
                Native.Abi.OH_Drawing_BitmapBuild(bitmap, (uint)width, (uint)height, (nint)(&format));
                nint canvas = Native.Abi.OH_Drawing_CanvasCreate();
                if (canvas == 0) return false;
                try
                {
                    Native.Abi.OH_Drawing_CanvasBind(canvas, bitmap);
                    Native.Abi.OH_Drawing_CanvasClear(canvas, 0);
                    Native.Abi.OH_Drawing_CanvasScale(canvas, (float)scaleX, (float)scaleY);
                    draw(canvas);
                    nint pixels = Native.Abi.OH_Drawing_BitmapGetPixels(bitmap);
                    if (pixels == 0) return false;
                    new ReadOnlySpan<int>((void*)pixels, checked(width * height)).CopyTo(argbOut);
                    return true;
                }
                finally
                {
                    Native.Abi.OH_Drawing_CanvasDestroy(canvas);
                }
            }
            finally
            {
                Native.Abi.OH_Drawing_BitmapDestroy(bitmap);
            }
        }
    }
}
