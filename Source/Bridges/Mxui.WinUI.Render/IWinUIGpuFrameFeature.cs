using Microsoft.UI.Xaml.Controls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinUI.Rendering;

/// <summary>Optional UI-thread GPU paint lifetime. The backend owns presentation
/// and must cancel publication even after a drawing session has been sealed.</summary>
public interface IWinUIGpuFrameFeature : IRenderSurfaceGpuDrawingFeature
{
    bool IsAvailable { get; }
    event EventHandler? StateChanged;
    void AttachPanel(SwapChainPanel panel);
    void DetachPanel();
    void BeginFrame(RenderSurfaceInfo info);
    void CompleteFrame(bool publish);
}
