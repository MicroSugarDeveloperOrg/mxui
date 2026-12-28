//-:cnd:noEmit
using MicroSugar.Mxui;
using MicroSugar.Mxui.HarmonyOS;
using MicroSugar.Mxui.HarmonyOS.Rendering;
#if MXUI_RENDER_GPU
using MicroSugar.Mxui.HarmonyOS.Rendering.OpenGLES;
#endif
#if MXUI_RENDER_VULKAN
using MicroSugar.Mxui.HarmonyOS.Rendering.ThreeD;
#endif
namespace MxuiProject.HarmonyOS;
internal static class PlatformStartup
{
    internal static ApplicationBuilder Configure(ApplicationBuilder builder)
    {
        builder.UseHarmonyOS();
#if MXUI_RENDER_VULKAN
        builder.UseVulkanRender();
#endif
#if MXUI_RENDER_GPU
        builder.UseNativeGPURender();
#else
        builder.UseRender();
#endif
        return builder;
    }
}
