namespace MicroSugar.Mxui.HarmonyOS;
// The shared host supplies the native exports; the application supplies these two members.
internal static unsafe partial class HarmonyOSEntryPoint
{
    private const string LogTag = "MxuiSingleProject";
    private static IMxuiApplication CreateApplication() => MxuiSingleApp.MxuiStartup.Create().Build();
}
