using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Rendering.ThreeD;
namespace MicroSugar.Mxui.WinUI.Rendering.ThreeD;
public static class WinUIRender3DBuilderExtensions
{
    public static ApplicationBuilder UseRender3D(this ApplicationBuilder builder)
        => builder.UseRender3D(new Render3DBackendRegistration("WinUI:Native3D", _ => new WinUIDirect3D11Session(),
            _ => new WinUIRenderSurfaceHost(enableDrawing: true), renderer => renderer.UseWin2DGpu2DRender(), app => RenderApplication.For(app).Mode == RenderDrawingMode.SkiaGpu ? new TriangleSurfaceSession() : new WinUIDirect3D11Session()));
}
