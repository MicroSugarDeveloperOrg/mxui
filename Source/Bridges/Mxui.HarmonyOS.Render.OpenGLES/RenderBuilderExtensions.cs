using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.HarmonyOS.Rendering.OpenGLES;

/// <summary>Static optional registration for HarmonyOS OpenGL ES 3.0 GPU 2D rendering.</summary>
public static class HarmonyOSOpenGlesRenderBuilderExtensions
{
    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder)
        => HarmonyOSRenderBuilderExtensions.UseRender(builder).UseRender(options =>
        {
            options.NativeGpu = true;
            options.Register(new RenderBackendRegistration(
                "HarmonyOS:NativeGpu",
                RenderDrawingMode.NativeGpu,
                _ => new OhosOpenGlesRenderSurfaceHost(),
                renderer => renderer.UseGpu2DRender()));
        });
}
