using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.GTK.Rendering;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

/// <summary>Independent Cairo bitmap capture, using the GTK3 platform text backend.</summary>
public sealed class GtkDrawingSnapshotBackend(long maximumPixelBytes = 256L * 1024 * 1024) : DrawingSnapshotBackend(maximumPixelBytes)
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
            return GtkTextLayout.Create(context, request, owner, 0);
        }, GtkDrawingSession.DetachedCoverage);
        return true;
    }

    protected override DrawingImage CaptureCore(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("Cairo capture requires little-endian ARGB32.");
        using (var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, info.PixelWidth, info.PixelHeight))
        {
            using (var context = new Cairo.Context(surface))
            {
                context.Scale(info.ScaleX, info.ScaleY);
                using var session = new GtkDrawingSession(context, info, () => { });
                painter(session.Context);
            }
            surface.Flush();
            return FromPremultipliedPixels(info, surface.Data, bgra: true);
        }
    }
}
