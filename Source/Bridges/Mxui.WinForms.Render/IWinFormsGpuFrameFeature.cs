namespace MicroSugar.Mxui.WinForms.Rendering;

/// <summary>Optional native GPU paint lifetime. Attach/Detach run on the UI
/// thread at the earliest teardown notification; parent destruction can already
/// invalidate the child's DC. BeginFrame brackets all expose/frame callbacks
/// and semantic flushing; CompleteFrame(false) must cancel even a sealed session.</summary>
public interface IWinFormsGpuFrameFeature : MicroSugar.Mxui.Rendering.IRenderSurfaceGpuDrawingFeature
{
    bool RequiresOwnDc { get; }
    bool IsAvailable { get; }
    event EventHandler? StateChanged;
    void AttachWindow(nint window);
    void DetachWindow();
    void BeginFrame(MicroSugar.Mxui.Rendering.RenderSurfaceInfo info);
    void CompleteFrame(bool publish);
}
