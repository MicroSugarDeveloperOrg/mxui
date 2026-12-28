using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.WinForms.Rendering;

/// <summary>Static optional bridge registration. Native resources are created per mounted view.</summary>
public static class WinFormsRenderBuilderExtensions
{
    public static ApplicationBuilder UseRender(this ApplicationBuilder builder)
        => builder.UseRender(options => options.Register(new RenderBackendRegistration("WinForms:Software", RenderDrawingMode.Software, _ => new WinFormsRenderSurfaceHost { EnablePreShowTextLayout = true }, null) { SupportsTransparentWindows = true, SupportsMultipleTransparentSurfaces = true }));
}
