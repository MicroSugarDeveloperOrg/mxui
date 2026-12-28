using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.Wasm.Rendering;

public static class WasmRenderRegistration
{
    public const string SurfaceInitializationKey = "Mxui.Wasm.RenderSurface";
    // These Use helpers select one default host mapping. Individual JS modules remain independent.
    public const string DrawingInitializationKey = "Mxui.Wasm.DefaultDrawingBackend";

    public static ApplicationBuilder UseWasmRenderSurface(this ApplicationBuilder builder,
        Func<IRenderSurfaceHost> hostFactory, string moduleUrl = "/Mxui.Wasm.Render/render.js")
    {
        if (hostFactory is null) throw new ArgumentNullException(nameof(hostFactory));
        return builder.UseWasmRenderModule(moduleUrl).UseViewHandler(() => new RenderProvider(hostFactory));
    }

    /// <summary>Declare only module loading; custom host mappings continue through ViewHandler registration.</summary>
    public static ApplicationBuilder UseWasmRenderModule(this ApplicationBuilder builder, string moduleUrl = "/Mxui.Wasm.Render/render.js")
        => builder.UseInitialization(new ApplicationInitialization(SurfaceInitializationKey,
                (_, cancellation) => WasmRenderSurfaceHost.InitializeAsync(moduleUrl, cancellation),
                configurationKey: moduleUrl, dependencies: new[] { WasmApplicationRegistration.CoreInitializationKey }));

    public static ApplicationBuilder UseRender(this ApplicationBuilder builder,
        string renderModuleUrl = "/Mxui.Wasm.Render/render.js", string drawingModuleUrl = "/Mxui.Wasm.Render/drawing.js")
        => builder.UseWasmRenderModule(renderModuleUrl).UseRender(options => options.Register(
            new RenderBackendRegistration("Wasm:Software:" + drawingModuleUrl, RenderDrawingMode.Software,
                _ => new WasmRenderSurfaceHost(enableDrawing: true), null,
                new ApplicationInitialization(DrawingInitializationKey,
                    (_, token) => WasmRenderSurfaceHost.InitializeDrawingAsync(drawingModuleUrl, token),
                    configurationKey: "Canvas2D:" + drawingModuleUrl, dependencies: new[] { SurfaceInitializationKey }))));

    public static ApplicationBuilder UseWasmDrawing(this ApplicationBuilder builder,
        string renderModuleUrl = "/Mxui.Wasm.Render/render.js", string drawingModuleUrl = "/Mxui.Wasm.Render/drawing.js")
        => builder.UseRender(renderModuleUrl, drawingModuleUrl);

    private sealed class RenderProvider : ViewHandlerProviderBase
    {
        public RenderProvider(Func<IRenderSurfaceHost> hostFactory) => this.RegisterRender(hostFactory);
        protected override IViewHandler? OnCreateViewHandler(Type type) => null;
    }
}
