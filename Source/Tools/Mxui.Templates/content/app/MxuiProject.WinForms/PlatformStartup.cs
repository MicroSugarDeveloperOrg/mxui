//-:cnd:noEmit
using MicroSugar.Mxui;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;
#if MXUI_RENDER_SKIA
using MicroSugar.Mxui.WinForms.Rendering.Skia;
#endif
#if MXUI_RENDER_VULKAN
using MicroSugar.Mxui.WinForms.Rendering.ThreeD;
#endif
namespace MxuiProject.WinForms;
internal static class PlatformStartup
{
    internal static ApplicationBuilder Configure(ApplicationBuilder builder)
    {
        builder.UseWinForms();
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
