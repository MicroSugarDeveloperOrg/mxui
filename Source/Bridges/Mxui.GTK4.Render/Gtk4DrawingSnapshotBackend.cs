using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.GTK4.Rendering;

/// <summary>Independent Cairo bitmap capture, using the GTK4 platform text backend.</summary>
public sealed class Gtk4DrawingSnapshotBackend(long maximumPixelBytes = 256L * 1024 * 1024) : DrawingSnapshotBackend(maximumPixelBytes)
{
    public override bool TryGetTextLayoutProvider(double pixelScale, out ITextLayoutProvider? provider)
    {
        base.TryGetTextLayoutProvider(pixelScale, out _);
        var owner = new object();
        provider = new SnapshotLayoutProvider(request =>
        {
            using var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, 1, 1);
            using var context = new Cairo.Context(surface);
            context.Scale(pixelScale, pixelScale);
            return Gtk4TextLayout.Create(context, request, owner, 0);
        }, Gtk4DrawingSession.DetachedCoverage);
        return true;
    }

    protected override DrawingImage CaptureCore(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("Cairo capture requires little-endian ARGB32.");
        using var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, info.PixelWidth, info.PixelHeight);
        using (var context = new Cairo.Context(surface))
        {
            context.Scale(info.ScaleX, info.ScaleY);
            using var session = new Gtk4DrawingSession(context, info, () => { }); painter(session.Context);
        }
        surface.Flush(); var data = surface.GetData(); var pixels = new byte[checked(info.PixelWidth * info.PixelHeight * 4)];
        for (var y = 0; y < info.PixelHeight; y++) data.Slice(y * surface.Stride, info.PixelWidth * 4).CopyTo(pixels.AsSpan(y * info.PixelWidth * 4));
        return FromPremultipliedPixels(info, pixels, bgra: true);
    }
}
