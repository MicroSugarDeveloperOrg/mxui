using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;
namespace MicroSugar.Mxui.GTK4.Rendering.ThreeD;
public static class GTK4Render3DBuilderExtensions
{
    public static ApplicationBuilder UseRender3D(this ApplicationBuilder builder)
        => builder.UseRender3D(new Render3DBackendRegistration("GTK4:Native3D", _ => new NativeRender3DRenderer(), _ => new Gtk4GlSurfaceHost(), createSession: _ => new TriangleSurfaceSession()));
}
