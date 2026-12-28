using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Supplies a test's own GTK host through the application's render route, as a platform
/// entry does. RenderSampleApp configures that route itself (GTK3 and GTK4 tests), so a per-provider DrawingContentView
/// registration is not selected and the application refuses to build without a backend.</summary>
internal static class GtkTestRender
{
    public static ApplicationBuilder UseTestRenderHost(this ApplicationBuilder builder,
        Func<IRenderSurfaceHost> createHost, RenderDrawingMode mode = RenderDrawingMode.Software)
    {
        if (mode == RenderDrawingMode.Dom) throw new ArgumentOutOfRangeException(nameof(mode));
        return builder.UseRender(options =>
        {
            options.NativeGpu = mode is RenderDrawingMode.NativeGpu or RenderDrawingMode.SkiaGpu;
            options.Skia = mode is RenderDrawingMode.SkiaSoftware or RenderDrawingMode.SkiaGpu;
            options.Register(new RenderBackendRegistration("GTK.Render.Tests:" + mode, mode, _ => createHost())
            { SupportsTransparentWindows = true, SupportsMultipleTransparentSurfaces = true });
        });
    }
}
