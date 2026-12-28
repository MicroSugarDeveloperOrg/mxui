using Foundation;
using MicroSugar.Mxui;
using SampleCore;
using MicroSugar.Mxui.iOS;

namespace Sample.iOS;

[Register("MxuiNativeSampleSceneDelegate")]
[Preserve(AllMembers = true)]
public sealed class SceneDelegate : MxuiWindowSceneDelegate
{
    protected override Task<bool> StartApplicationAsync() =>
        ApplicationBuilder.UseMxuiApp<MxuiApp>()
                .UseIOS()
                .Build()
                .RunAsync();
}
