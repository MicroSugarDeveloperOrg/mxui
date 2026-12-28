using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.iOS.Rendering;

/// <summary>Static optional bridge registration. Native resources are created per mounted view.</summary>
public static class IOSRenderBuilderExtensions
{
    public static ApplicationBuilder UseRender(this ApplicationBuilder builder)
        => builder.UseRender(options => options.Register(new RenderBackendRegistration("iOS:Software", RenderDrawingMode.Software, _ => new IOSRenderSurfaceHost(enableDrawing: true), null)));
}
