using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Rendering.Hosting;

public static class DrawingContentRegistration
{
    /// <summary>Registers only the native-layout surface adapter, never drawing content or IButton.</summary>
    public static void RegisterDrawingContentViews(this IViewHandlerProvider provider, Func<IRenderSurfaceHost> hostFactory)
    {
        if (provider is null) throw new ArgumentNullException(nameof(provider));
        if (hostFactory is null) throw new ArgumentNullException(nameof(hostFactory));
        provider.AppendViewHandler<DrawingContentView>(() => new DrawingContentViewHandler(hostFactory()));
    }
}
