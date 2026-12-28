using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.HarmonyOS.Rendering;
using MicroSugar.Mxui.HarmonyOS.Rendering.OpenGLES;

namespace MicroSugar.Mxui.HarmonyOS;

internal static unsafe partial class HarmonyOSEntryPoint
{
    private const string LogTag = "MxuiGallery";

    private static IMxuiApplication CreateApplication()
        => ApplicationBuilder.UseMxuiApp<GallerySampleApp>()
            .UseGallerySample(compact: true, renderFailure: error => Log(3, $"Render failure: {error.Message}"))
            .UseRender()
            .UseHarmonyOS()
            .UseNativeGPURender()
            .Build();
}
