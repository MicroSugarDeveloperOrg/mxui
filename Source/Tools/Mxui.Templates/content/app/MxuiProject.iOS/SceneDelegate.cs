using Foundation;
using MicroSugar.Mxui;
using MicroSugar.Mxui.iOS;

namespace MxuiProject.iOS;

[Register("MxuiTemplateSceneDelegate")]
[Preserve(AllMembers = true)]
public sealed class SceneDelegate : MxuiWindowSceneDelegate
{
    protected override Task<bool> StartApplicationAsync() =>
        PlatformStartup.Configure(ApplicationBuilder.UseMxuiApp<App>()).Build().RunAsync();
}
