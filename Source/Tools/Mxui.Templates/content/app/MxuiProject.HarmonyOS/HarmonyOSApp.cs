namespace MicroSugar.Mxui.HarmonyOS;
// The host in Mxui.Sdk supplies the native exports; the application supplies these two members.
internal static unsafe partial class HarmonyOSEntryPoint
{
    private const string LogTag = "MxuiProject";
    private static IMxuiApplication CreateApplication() => global::MxuiProject.HarmonyOS.PlatformStartup.Configure(ApplicationBuilder.UseMxuiApp<global::MxuiProject.App>()).Build();
}
