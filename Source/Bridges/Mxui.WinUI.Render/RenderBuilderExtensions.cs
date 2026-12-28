using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Rendering.Win2D;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.WinUI.Rendering;

/// <summary>Static optional bridge registration. Native resources are created per mounted view.</summary>
public static class WinUIRenderBuilderExtensions
{
    public static ApplicationBuilder UseRender(this ApplicationBuilder builder)
        => builder.UseRender(options => options.Register(new RenderBackendRegistration("WinUI:Software", RenderDrawingMode.Software, _ => new WinUIRenderSurfaceHost(enableDrawing: true) { EnablePreShowTextLayout = true }, renderer => renderer.UseWin2DRender(), FontPrewarm) { SupportsTransparentWindows = true, SupportsMultipleTransparentSurfaces = true }));

    // The first window's construction keeps the UI thread busy before any text is measured. Loading the
    // registered font files and DirectWrite fallback on a worker meanwhile takes them off the first frame.
    // Startup never waits for it: a layout that arrives first loads, or waits for, only the face it needs.
    private static readonly ApplicationInitialization FontPrewarm = new("WinUI:Software:Win2DFonts", static (context, cancellation) =>
    {
        if (context.Application is IFontRegistryProvider { Fonts: { IsSealed: true } registry })
            _ = Task.Run(() =>
            {
                try { Win2DFonts.Prewarm(registry); }
                catch (Exception) { /* Best effort: the first layout resolves fonts on its own. */ }
            });
        return Task.CompletedTask;
    });
}
