using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Rendering.ThreeD.Direct3D11;
using MicroSugar.Mxui.Rendering.ThreeD;
namespace MicroSugar.Mxui.WinForms.Rendering.ThreeD;
public static class WinFormsRender3DBuilderExtensions
{
    public static ApplicationBuilder UseRender3D(this ApplicationBuilder builder)
        => builder.UseRender3D(new Render3DBackendRegistration("WinForms:Native3D", _ => new NativeRender3DRenderer(), _ => new WinFormsDirect3D11SurfaceHost(), createSession: app => RenderApplication.For(app).Mode == RenderDrawingMode.SkiaGpu ? new TriangleSurfaceSession() : new Direct3D11Session()));
}
