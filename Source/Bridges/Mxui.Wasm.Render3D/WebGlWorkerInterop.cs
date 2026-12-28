using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm.Rendering.ThreeD;
internal static partial class WebGlWorkerInterop
{
    internal const string Module = "mxui-webgl3d-worker";
    [JSImport("createDevice", Module)]
    internal static partial JSObject CreateDevice(JSObject canvas);
    [JSImport("disposeDevice", Module)]
    internal static partial void DisposeDevice(JSObject device);
    [JSImport("isLost", Module)]
    internal static partial bool IsLost(JSObject device);
    [JSImport("createTarget", Module)]
    internal static partial JSObject CreateTarget(JSObject device, int width, int height);
    [JSImport("disposeTarget", Module)]
    internal static partial void DisposeTarget(JSObject target);
    [JSImport("createPipeline", Module)]
    internal static partial JSObject CreatePipeline(JSObject device);
    [JSImport("disposePipeline", Module)]
    internal static partial void DisposePipeline(JSObject pipeline);
    [JSImport("drawMeshesAsync", Module)]
    [return: JSMarshalAs<JSType.Promise<JSType.Object>>]
    internal static partial Task<JSObject> DrawMeshesAsync(JSObject pipeline, JSObject target, string packet, bool transparent);
    [JSImport("drawSceneAsync", Module)]
    [return: JSMarshalAs<JSType.Promise<JSType.Object>>]
    internal static partial Task<JSObject> DrawSceneAsync(JSObject pipeline, JSObject target, byte[] packet, bool transparent);
    [JSImport("present", Module)]
    internal static partial void Present(JSObject device, JSObject target, int x, int y, int width, int height);
    [JSImport("shutdown", Module)]
    internal static partial void Shutdown(JSObject canvas);
}
