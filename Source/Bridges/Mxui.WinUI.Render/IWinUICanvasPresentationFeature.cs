using Microsoft.Graphics.Canvas;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinUI.Rendering;

/// <summary>UI-thread Win2D-to-composition-surface GPU copy, without CPU readback.
/// Borrowed bitmap is valid for this call only; host owns the drawing surfaces and presentation visual.</summary>
public interface IWinUICanvasPresentationFeature : IRenderSurfaceFeature
{
    void PresentCanvas(CanvasRenderTarget target, RenderSurfaceInfo info);
}
