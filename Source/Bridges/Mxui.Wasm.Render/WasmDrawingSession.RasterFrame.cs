using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm.Rendering;

internal sealed partial class WasmDrawingSession
{
    internal void DrawRasterFrame(Span<byte> pixels, int width, int height, int rowBytes)
    {
        CheckAccess();
        WasmRasterFrameInterop.Draw(ImmediateSession, pixels, width, height, rowBytes);
    }
}

internal static partial class WasmRasterFrameInterop
{
    [JSImport("drawRasterFrame", WasmDrawingInterop.Module)]
    internal static partial void Draw(JSObject session, [JSMarshalAs<JSType.MemoryView>] Span<byte> pixels,
        int width, int height, int rowBytes);
}
