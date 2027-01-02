using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;

namespace MicroSugar.Mxui.Wasm.Rendering.ThreeD;

public static class WasmWebGl3DRegistration
{
    public static ApplicationBuilder UseWasmWebGl3D(this ApplicationBuilder builder,
        string renderModuleUrl = "/Mxui.Wasm.Render/render.js", string moduleUrl = "/Mxui.Wasm.Render3D/webgl3d.js")
        => builder.UseWasmRenderModule(renderModuleUrl).UseRender3D(new Render3DBackendRegistration("Wasm:WebGL3D", _ => new WasmWebGl3DSession(), _ => new WasmWebGlSurfaceHost(), createSession: _ => new TriangleSurfaceSession()))
            .UseInitialization(new ApplicationInitialization("Mxui.Wasm.WebGl3D",
                (_, cancellation) => WasmWebGlSurfaceHost.InitializeBackendAsync(moduleUrl, cancellation),
                configurationKey: moduleUrl, dependencies: new[] { WasmRenderRegistration.SurfaceInitializationKey }));
    /// <summary>Explicit native 3D worker owner. Does not enable texture sharing
    /// with main-thread WebGL2 or CanvasKit, or require .NET threading/AOT.</summary>
    public static ApplicationBuilder UseWasmWorkerWebGl3D(this ApplicationBuilder builder,
        string renderModuleUrl = "/Mxui.Wasm.Render/render.js", string moduleUrl = "/Mxui.Wasm.Render3D/webgl3d-worker-client.js")
        => builder.UseWasmRenderModule(renderModuleUrl).UseRender3D(new Render3DBackendRegistration("Wasm:WorkerWebGL3D", _ => new WasmWebGl3DSession(), _ => new WasmWebGlSurfaceHost(true), createSession: _ => new TriangleSurfaceSession()))
            .UseInitialization(new ApplicationInitialization("Mxui.Wasm.WorkerWebGl3D",
                async (_, cancellation) => { await System.Runtime.InteropServices.JavaScript.JSHost.ImportAsync(WebGlWorkerInterop.Module, moduleUrl, cancellation); },
                configurationKey: moduleUrl, dependencies: new[] { WasmRenderRegistration.SurfaceInitializationKey }));
    public static ApplicationBuilder UseRender3D(this ApplicationBuilder builder, bool worker = false)
        => worker ? builder.UseWasmWorkerWebGl3D() : builder.UseWasmWebGl3D();
}
