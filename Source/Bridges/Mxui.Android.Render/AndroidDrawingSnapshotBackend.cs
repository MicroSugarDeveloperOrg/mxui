using global::Android.Graphics;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.Android.Rendering;

/// <summary>Independent Android Canvas bitmap capture; no SurfaceView or EGL context is acquired.</summary>
public sealed class AndroidDrawingSnapshotBackend(long maximumPixelBytes = 256L * 1024 * 1024) : DrawingSnapshotBackend(maximumPixelBytes)
{
    public override bool TryGetTextLayoutProvider(double pixelScale, out ITextLayoutProvider? provider)
    {
        base.TryGetTextLayoutProvider(pixelScale, out _);
        var owner = new object();
        provider = new SnapshotLayoutProvider(request =>
        {
            return AndroidTextLayout.Create(request, owner, 0);
        }, AndroidDrawingSession.DetachedCoverage);
        return true;
    }

    protected override DrawingImage CaptureCore(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        using var bitmap = Bitmap.CreateBitmap(info.PixelWidth, info.PixelHeight, Bitmap.Config.Argb8888!) ?? throw new InvalidOperationException("Bitmap allocation failed.");
        using var effects = new AndroidEffectBitmapCache();
        using (var session = new AndroidDrawingSession(null, info, new object(), () => { }, new DrawingRasterEffectCache(), effects,
            transparentOverlay: true, bitmapTarget: bitmap)) painter(session.Context);
        // GetPixels returns straight ARGB, regardless of the bitmap's premultiplied storage.
        var argb = new int[checked(info.PixelWidth * info.PixelHeight)];
        bitmap.GetPixels(argb, 0, info.PixelWidth, 0, 0, info.PixelWidth, info.PixelHeight);
        var pixels = new byte[checked(argb.Length * 4)];
        for (var i = 0; i < argb.Length; i++)
        {
            var p = (uint)argb[i]; var offset = i * 4;
            pixels[offset] = (byte)(p >> 16); pixels[offset + 1] = (byte)(p >> 8);
            pixels[offset + 2] = (byte)p; pixels[offset + 3] = (byte)(p >> 24);
        }
        return DrawingImage.FromRgba32(info.PixelWidth, info.PixelHeight, pixels);
    }
}
