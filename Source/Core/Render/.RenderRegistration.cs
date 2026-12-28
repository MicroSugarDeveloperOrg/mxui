
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.Rendering;

public static class RenderRegistration
{
    public static void RegisterRender(this IViewHandlerProvider provider, Func<IRenderSurfaceHost> hostFactory)
    {
        if (provider == null) throw new ArgumentNullException(nameof(provider));
        if (hostFactory == null) throw new ArgumentNullException(nameof(hostFactory));
        provider.RegisterRenderSurfaces(hostFactory);
        provider.RegisterDrawingContentViews(hostFactory);
    }
}
