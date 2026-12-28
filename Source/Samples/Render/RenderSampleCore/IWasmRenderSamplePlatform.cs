using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Browser-only hooks for the shared Wasm validation scene.</summary>
public interface IWasmRenderSamplePlatform
{
    IDisposable SubscribeClick(Button button, Action callback);
    void SetSurfaceGroupVisible(StackPanel group, bool visible);
    string GetResourceDiagnostics();
    string GetTextLayoutDiagnostics();
    IRenderSurfaceRenderer CreateViewportRenderer();
    IRenderSurfaceRenderer TrackRenderer(IRenderSurfaceRenderer renderer);
}
