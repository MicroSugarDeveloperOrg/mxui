//-:cnd:noEmit
using MicroSugar.Mxui;
using MicroSugar.Mxui.macOS;
using MicroSugar.Mxui.macOS.Rendering;
#if MXUI_RENDER_SKIA
using MicroSugar.Mxui.macOS.Rendering.Skia;
#elif MXUI_RENDER_GPU
using MicroSugar.Mxui.macOS.Rendering.Metal;
#endif
#if MXUI_RENDER_VULKAN
using MicroSugar.Mxui.macOS.Rendering.ThreeD;
#endif
namespace MxuiProject.macOS;
internal static class PlatformStartup
{
    internal static ApplicationBuilder Configure(ApplicationBuilder builder)
    {
        builder.UseMacOS();
#if MXUI_RENDER_VULKAN
        builder.UseVulkanRender();
#endif
#if MXUI_RENDER_SKIA
        builder.UseSkiaRender();
#if MXUI_RENDER_GPU
        builder.UseNativeGPURender();
#endif
#elif MXUI_RENDER_GPU
        builder.UseNativeGPURender();
#else
        builder.UseRender();
#endif
        return builder;
    }
}
