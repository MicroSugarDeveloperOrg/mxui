using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Rendering.ThreeD;
namespace MicroSugar.Mxui.WinUI.Rendering.ThreeD;
public static class WinUIRender3DBuilderExtensions
{
    public static ApplicationBuilder UseRender3D(this ApplicationBuilder builder)
        => builder.UseRender3D(new Render3DBackendRegistration("WinUI:Native3D", _ => new WinUIAdaptiveRender3DSession(),
            _ => new WinUIRenderSurfaceHost(enableDrawing: true), renderer => renderer.UseWin2DGpu2DRender(), _ => new WinUIAdaptiveRender3DSession()));
}
