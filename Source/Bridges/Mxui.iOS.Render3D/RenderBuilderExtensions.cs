using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;
namespace MicroSugar.Mxui.iOS.Rendering.ThreeD;
public static class IOSRender3DBuilderExtensions
{
    public static ApplicationBuilder UseRender3D(this ApplicationBuilder builder)
        => builder.UseRender3D(new Render3DBackendRegistration("iOS:Native3D", _ => new NativeRender3DRenderer(), _ => new IOSMetalSurfaceHost(), createSession: _ => new TriangleSurfaceSession()));
}
