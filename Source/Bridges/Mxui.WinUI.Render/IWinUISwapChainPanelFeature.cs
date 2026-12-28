using Microsoft.UI.Xaml.Controls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinUI.Rendering;

/// <summary>
/// Borrowed panel for the current surface generation. The renderer owns its device, swap chain,
/// binding through WinUI's ISwapChainPanelNative, and Present. It must unbind the swap chain
/// during Detach, and must not remove or dispose the panel. Access only on the UI thread.
/// This feature does not imply that a GPU device or swap chain has already been created.
/// </summary>
public interface IWinUISwapChainPanelFeature : IRenderSurfaceFeature
{
    SwapChainPanel Panel { get; }
}
