//-:cnd:noEmit
using MicroSugar.Mxui;
using MicroSugar.Mxui.iOS;
using MicroSugar.Mxui.iOS.Rendering;
#if MXUI_RENDER_SKIA
using MicroSugar.Mxui.iOS.Rendering.Skia;
#elif MXUI_RENDER_GPU
using MicroSugar.Mxui.iOS.Rendering.Metal;
#endif
#if MXUI_RENDER_VULKAN
using MicroSugar.Mxui.iOS.Rendering.ThreeD;
#endif
namespace MxuiProject.iOS;
internal static class PlatformStartup
{
    internal static ApplicationBuilder Configure(ApplicationBuilder builder)
    {
        builder.UseIOS();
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
