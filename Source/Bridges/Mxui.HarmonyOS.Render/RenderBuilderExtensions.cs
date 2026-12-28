using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

/// <summary>Static optional HarmonyOS 2D render bridge registration.</summary>
public static class HarmonyOSRenderBuilderExtensions
{
    /// <param name="builder">The application builder.</param>
    /// <param name="independentComposition">Runs eligible animations and scrolling of software drawing on a GPU thread,
    /// in a transparent layer above each drawing surface. Off by default until it is verified on devices.</param>
    public static ApplicationBuilder UseRender(this ApplicationBuilder builder, bool independentComposition = false)
        => builder.UseRender(options => options.Register(new RenderBackendRegistration(
            "HarmonyOS:Software",
            RenderDrawingMode.Software,
            _ => new OhosRenderSurfaceHost().EnableSoftware(new OhosWindowBuffer(), independentComposition))));
}
