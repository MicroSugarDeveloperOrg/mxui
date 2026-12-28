using MicroSugar.Mxui.HarmonyOS.Rendering.OpenGLES;

namespace MicroSugar.Mxui.HarmonyOS;

internal static unsafe partial class HarmonyOSEntryPoint
{
    private const string LogTag = "MxuiSample";

    private static IMxuiApplication CreateApplication()
        => ApplicationBuilder.UseMxuiApp<global::SampleCore.MxuiApp>()
            .UseHarmonyOS()
            .UseNativeGPURender()
            .Build();
}
