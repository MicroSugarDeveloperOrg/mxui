namespace MicroSugar.Mxui.Rendering;

/// <summary>All calls are serialized on the host UI thread. The caller owns the renderer instance.
/// Attach must clean up partially allocated resources if it throws. Detach releases surface resources,
/// not the renderer itself. Render owns presentation; the controller never presents a second time.</summary>
public interface IRenderSurfaceRenderer
{
    void Attach(IRenderSurface surface);
    void Resize(RenderSurfaceInfo info);
    void Render(RenderFrame frame);
    void Detach();
}
