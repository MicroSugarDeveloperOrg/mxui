using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.macOS.Rendering;

/// <summary>Static optional bridge registration. Native resources are created per mounted view.</summary>
public static class MacOSRenderBuilderExtensions
{
    public static ApplicationBuilder UseRender(this ApplicationBuilder builder)
        => builder.UseRender(options => options.Register(new RenderBackendRegistration("macOS:Software", RenderDrawingMode.Software, _ => new MacOSRenderSurfaceHost(enableDrawing: true, enablePartialRepaint: true), null) { SupportsTransparentWindows = true, SupportsMultipleTransparentSurfaces = true }));
}
