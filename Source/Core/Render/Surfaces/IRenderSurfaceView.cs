namespace MicroSugar.Mxui.Rendering;

public interface IRenderSurfaceView : IView, IVirtualView
{
    IRenderSurfaceRenderer? Renderer { get; }
    RenderMode RenderMode { get; }
    void OnRenderFailed(Exception error);
}
