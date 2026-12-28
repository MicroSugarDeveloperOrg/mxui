using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.GTK.Rendering;

/// <summary>Static optional bridge registration. Native resources are created per mounted view.</summary>
public static class GTKRenderBuilderExtensions
{
    public static ApplicationBuilder UseRender(this ApplicationBuilder builder)
        => builder.UseRender(options => options.Register(new RenderBackendRegistration("GTK:Software", RenderDrawingMode.Software, _ => new GtkRenderSurfaceHost(), null) { SupportsTransparentWindows = true, SupportsMultipleTransparentSurfaces = true }));
}
