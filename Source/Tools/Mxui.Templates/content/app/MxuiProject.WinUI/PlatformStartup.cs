//-:cnd:noEmit
using MicroSugar.Mxui;
using MicroSugar.Mxui.WinUI;
using MicroSugar.Mxui.WinUI.Rendering;
#if MXUI_RENDER_SKIA
using MicroSugar.Mxui.WinUI.Rendering.Skia;
#endif
#if MXUI_RENDER_VULKAN
using MicroSugar.Mxui.WinUI.Rendering.ThreeD.Vulkan;
#endif
namespace MxuiProject.WinUI;
internal static class PlatformStartup
{
    internal static ApplicationBuilder Configure(ApplicationBuilder builder)
    {
        builder.UseWinUI();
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
