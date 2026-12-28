using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.GTK4.Rendering;

/// <summary>Static optional bridge registration. Native resources are created per mounted view.</summary>
public static class GTK4RenderBuilderExtensions
{
    public static ApplicationBuilder UseRender(this ApplicationBuilder builder)
        => builder.UseRender(options => options.Register(new RenderBackendRegistration("GTK4:Software", RenderDrawingMode.Software, _ => new Gtk4RenderSurfaceHost(), null) { SupportsTransparentWindows = true, SupportsMultipleTransparentSurfaces = true }));
}
