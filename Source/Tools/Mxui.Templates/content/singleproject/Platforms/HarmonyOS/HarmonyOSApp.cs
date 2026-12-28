namespace MicroSugar.Mxui.HarmonyOS;
// The host in Mxui.Sdk supplies the native exports; the application supplies these two members.
internal static unsafe partial class HarmonyOSEntryPoint
{
    private const string LogTag = "MxuiSingleProject";
    private static IMxuiApplication CreateApplication() => global::MxuiSingleProject.MxuiStartup.Create().Build();
}
