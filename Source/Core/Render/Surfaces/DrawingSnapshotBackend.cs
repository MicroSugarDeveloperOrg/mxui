namespace MicroSugar.Mxui.Rendering;

/// <summary>Bounded independent bitmap capture. Implementations never acquire a live window surface.</summary>
public abstract class DrawingSnapshotBackend : IDrawingSnapshotFeature, IDrawingSnapshotTextSource
{
    public virtual bool TryGetTextLayoutProvider(double pixelScale, out ITextLayoutProvider? provider)
    {
        if (!(pixelScale > 0) || double.IsInfinity(pixelScale)) throw new ArgumentOutOfRangeException(nameof(pixelScale));
        provider = null;
        return false;
    }

    public long MaximumPixelBytes { get; }
    protected DrawingSnapshotBackend(long maximumPixelBytes = 256L * 1024 * 1024)
    {
        if (maximumPixelBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumPixelBytes));
        MaximumPixelBytes = maximumPixelBytes;
    }
    public DrawingImage Capture(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        if (info is null) throw new ArgumentNullException(nameof(info));
        if (painter is null) throw new ArgumentNullException(nameof(painter));
        if (info.PixelWidth <= 0 || info.PixelHeight <= 0 || info.LogicalSize.Width <= 0 || info.LogicalSize.Height <= 0)
            throw new ArgumentException("Snapshot dimensions must be positive.", nameof(info));
        var count = (long)info.PixelWidth * info.PixelHeight;
        if (count > MaximumPixelBytes / 4 || count > int.MaxValue / 4)
            throw new InvalidOperationException("Snapshot pixel budget exceeded.");
        var image = CaptureCore(info, context =>
        {
            using (context.Save()) { context.ClipRectangle(new Rect(info.LogicalSize)); painter(context); }
        });
        if (image.PixelWidth != info.PixelWidth || image.PixelHeight != info.PixelHeight)
            throw new InvalidOperationException("Snapshot backend returned an unexpected size.");
        return image;
    }
    protected abstract DrawingImage CaptureCore(RenderSurfaceInfo info, Action<IDrawingContext> painter);

    /// <summary>Converts an owned, tightly packed premultiplied buffer to immutable straight RGBA.</summary>
    protected static DrawingImage FromPremultipliedPixels(RenderSurfaceInfo info, byte[] pixels, bool bgra)
    {
        if (pixels.Length != checked(info.PixelWidth * info.PixelHeight * 4)) throw new ArgumentException("Invalid pixel count.", nameof(pixels));
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var a = pixels[i + 3]; var r = pixels[i + (bgra ? 2 : 0)]; var b = pixels[i + (bgra ? 0 : 2)];
            pixels[i] = Straight(r, a); pixels[i + 1] = Straight(pixels[i + 1], a); pixels[i + 2] = Straight(b, a);
        }
        return DrawingImage.FromOwnedRgba32(info.PixelWidth, info.PixelHeight, pixels);
    }
    private static byte Straight(byte value, byte alpha) => alpha == 0 ? (byte)0 : (byte)Math.Min(255, (value * 255 + alpha / 2) / alpha);
}
