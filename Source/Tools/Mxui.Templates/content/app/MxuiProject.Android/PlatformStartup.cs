//-:cnd:noEmit
using MicroSugar.Mxui;
using MicroSugar.Mxui.Android;
using MicroSugar.Mxui.Android.Rendering;
#if MXUI_RENDER_SKIA
using MicroSugar.Mxui.Android.Rendering.Skia;
#elif MXUI_RENDER_GPU
using MicroSugar.Mxui.Android.Rendering.OpenGLES;
#endif
#if MXUI_RENDER_VULKAN
using MicroSugar.Mxui.Android.Rendering.ThreeD;
#endif
namespace MxuiProject.Android;
internal static class PlatformStartup
{
    internal static ApplicationBuilder Configure(ApplicationBuilder builder)
    {
        builder.UseAndroid();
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
