using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;
namespace MicroSugar.Mxui.Android.Rendering.ThreeD;
public static class AndroidRender3DBuilderExtensions
{
    public static ApplicationBuilder UseRender3D(this ApplicationBuilder builder)
        => builder.UseRender3D(new Render3DBackendRegistration("Android:Native3D", _ => new NativeRender3DRenderer(), _ => new AndroidGlSurfaceHost(AndroidContext.CurrentActivity ?? throw new InvalidOperationException("No current Mxui Activity.")), createSession: _ => new TriangleSurfaceSession()));
}
