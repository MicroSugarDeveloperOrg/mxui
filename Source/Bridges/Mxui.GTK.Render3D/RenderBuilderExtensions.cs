using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;
namespace MicroSugar.Mxui.GTK.Rendering.ThreeD;
public static class GTKRender3DBuilderExtensions
{
    public static ApplicationBuilder UseRender3D(this ApplicationBuilder builder)
        => builder.UseRender3D(new Render3DBackendRegistration("GTK:Native3D", _ => new NativeRender3DRenderer(), _ => new GtkGlSurfaceHost(), createSession: _ => new TriangleSurfaceSession()));
}
