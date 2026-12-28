using Foundation;
using MicroSugar.Mxui.iOS;

namespace MxuiSingleApp;

[Register("MxuiSingleProjectSceneDelegate")]
[Preserve(AllMembers = true)]
public sealed class SceneDelegate : MxuiWindowSceneDelegate
{
    protected override Task<bool> StartApplicationAsync() =>
        MxuiStartup.Create().Build().RunAsync();
}
