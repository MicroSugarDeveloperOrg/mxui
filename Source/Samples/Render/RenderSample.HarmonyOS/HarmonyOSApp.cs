using MicroSugar.Mxui.HarmonyOS.Rendering;
using MicroSugar.Mxui.HarmonyOS.Rendering.OpenGLES;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.HarmonyOS;

internal static unsafe partial class HarmonyOSEntryPoint
{
    private const string LogTag = "MxuiRender";

    private static IMxuiApplication CreateApplication()
        => ApplicationBuilder.UseMxuiApp<RenderSampleApp>()
            .UseRenderSample(renderFailure: error => Log(3, $"Render failure: {error.Message}"))
            .UseRender()
            .UseHarmonyOS()
            .UseMultiWindow()
            .UseNativeGPURender()
            .Build();
}
