using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm.Rendering.ThreeD;

internal static partial class WebGlInterop
{
    internal const string Module = "mxui-webgl3d";
    [JSImport("createDevice", Module)] internal static partial JSObject CreateDevice(JSObject canvas);
    [JSImport("disposeDevice", Module)] internal static partial void DisposeDevice(JSObject device);
    [JSImport("isLost", Module)] [return: JSMarshalAs<JSType.Boolean>] internal static partial bool IsLost(JSObject device);
    [JSImport("createTarget", Module)] internal static partial JSObject CreateTarget(JSObject device, int width, int height);
    [JSImport("disposeTarget", Module)] internal static partial void DisposeTarget(JSObject target);
    [JSImport("createPipeline", Module)] internal static partial JSObject CreatePipeline(JSObject device);
    [JSImport("disposePipeline", Module)] internal static partial void DisposePipeline(JSObject pipeline);
    [JSImport("getMeshDiagnostics", Module)] internal static partial JSObject GetMeshDiagnostics(JSObject pipeline);
    [JSImport("drawMeshes", Module)] internal static partial void DrawMeshes(JSObject pipeline, JSObject target, string packet, bool transparent);
    [JSImport("drawScene", Module)] internal static partial void DrawScene(JSObject pipeline, JSObject target, byte[] packet, bool transparent);
    [JSImport("drawCube", Module)] internal static partial void DrawCube(JSObject pipeline, JSObject target,
        [JSMarshalAs<JSType.MemoryView>] Span<double> matrix, [JSMarshalAs<JSType.Boolean>] bool transparent, [JSMarshalAs<JSType.Boolean>] bool hasContent);
    [JSImport("present", Module)] internal static partial void Present(JSObject device, JSObject target, int x, int y, int width, int height);
}