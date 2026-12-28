using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("browser")]

namespace MicroSugar.Mxui.Wasm.Rendering;

/// <summary>Borrowed HTMLCanvasElement. Renderer chooses its context and owns drawing/presentation.
/// Do not dispose this JS proxy, remove the element, change its width/height or transfer it offscreen.
/// A canvas cannot switch between incompatible context modes; use a new host to change modes.</summary>
public interface IWasmCanvasFeature : IRenderSurfaceFeature
{
    JSObject Canvas { get; }
}
