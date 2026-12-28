using Foundation;
using MicroSugar.Mxui.iOS;

namespace MxuiSingleProject;

[Register("MxuiTemplateSceneDelegate")]
[Preserve(AllMembers = true)]
public sealed class SceneDelegate : MxuiWindowSceneDelegate
{
    protected override Task<bool> StartApplicationAsync() =>
        MxuiStartup.Create().Build().RunAsync();
}
