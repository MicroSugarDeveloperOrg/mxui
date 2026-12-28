using HarmonyOS.Device.Tests;
using MicroSugar.Mxui.HarmonyOS.Rendering;
using MicroSugar.Mxui.HarmonyOS.Rendering.OpenGLES;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.HarmonyOS;

internal static unsafe partial class HarmonyOSEntryPoint
{
    private const string LogTag = "MxuiProbe";

    private static IMxuiApplication CreateApplication()
    {
        ProbeApp.Log = message => Log(1, message);
        return ApplicationBuilder.UseMxuiApp<ProbeApp>()
            .UseRender()
            .UseHarmonyOS()
            .UseMultiWindow()
            .UseNativeGPURender()
            .Build();
    }
}
