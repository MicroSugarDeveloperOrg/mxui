namespace MicroSugar.Mxui.Rendering;

public static class RenderSurfaceRegistration
{
    /// <summary>Register exact view types; register custom subclasses separately with RegisterRenderSurface.</summary>
    public static void RegisterRenderSurfaces(this IViewHandlerProvider provider, Func<IRenderSurfaceHost> hostFactory)
    {
        provider.RegisterRenderSurface<DrawingSurface>(hostFactory);
        provider.RegisterRenderSurface<Viewport3D>(hostFactory);
    }
    public static void RegisterRenderSurface<TView>(this IViewHandlerProvider provider, Func<IRenderSurfaceHost> hostFactory)
        where TView : RenderSurfaceView
    {
        if (provider is null) throw new ArgumentNullException(nameof(provider));
        if (hostFactory is null) throw new ArgumentNullException(nameof(hostFactory));
        provider.AppendViewHandler<TView>(() => new RenderSurfaceHandler(hostFactory()));
    }
}
