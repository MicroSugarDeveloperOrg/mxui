using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Gdi;

namespace MicroSugar.Mxui.WinForms.Rendering;

/// <summary>Independent GDI+ bitmap capture; no HWND, Skia or live GPU context is required.</summary>
public sealed class WinFormsDrawingSnapshotBackend(long maximumPixelBytes = 256L * 1024 * 1024) : DrawingSnapshotBackend(maximumPixelBytes)
{
    public override bool TryGetTextLayoutProvider(double pixelScale, out ITextLayoutProvider? provider)
    {
        base.TryGetTextLayoutProvider(pixelScale, out _);
        provider = new SnapshotTextProvider(pixelScale);
        return true;
    }

    private sealed class SnapshotTextProvider(double scale) : GdiSnapshotTextProvider(scale, WinFormsFonts.DefaultFamily), MicroSugar.Mxui.Typography.IFontCoverageSource
    {
        public MicroSugar.Mxui.Typography.IFontCoverage FontCoverage => WinFormsDrawingSession.DetachedCoverage;
    }

    protected override DrawingImage CaptureCore(RenderSurfaceInfo info, Action<IDrawingContext> painter) =>
        FromPremultipliedPixels(info, GdiDrawingSnapshotBackend.Capture(info, painter,
            static (graphics, info) => new WinFormsDrawingSession(graphics, info, static () => { })), bgra: true);
}
