using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;
namespace MicroSugar.Mxui.macOS.Rendering.ThreeD;
public static class MacOSRender3DBuilderExtensions
{
    public static ApplicationBuilder UseRender3D(this ApplicationBuilder builder)
        => builder.UseRender3D(new Render3DBackendRegistration("macOS:Native3D", _ => new NativeRender3DRenderer(), _ => new MacOSMetalSurfaceHost(), createSession: _ => new TriangleSurfaceSession()));
}
