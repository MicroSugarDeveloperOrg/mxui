using MicroSugar.Mxui;
using MicroSugar.Mxui.HarmonyOS;
using MicroSugar.Mxui.HarmonyOS.Rendering;
#if MXUI_RENDER_GPU
using MicroSugar.Mxui.HarmonyOS.Rendering.OpenGLES;
#endif
namespace MxuiSingleApp;
public static partial class MxuiStartup
{
    static partial void ConfigurePlatform(ApplicationBuilder builder)
    {
        builder.UseHarmonyOS();
#if MXUI_RENDER_GPU
        builder.UseNativeGPURender();
#else
        builder.UseRender();
#endif
    }
}
