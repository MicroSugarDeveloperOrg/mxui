using Foundation;
using MicroSugar.Mxui.iOS;
using MicroSugar.Mxui.iOS.Rendering;

namespace MicroSugar.Mxui.GallerySample.iOS;

[Register("MxuiGallerySceneDelegate")]
[Preserve(AllMembers = true)]
public sealed class SceneDelegate : MxuiWindowSceneDelegate
{
    protected override Task<bool> StartApplicationAsync() => ApplicationBuilder.UseMxuiApp<GallerySampleApp>()
        .UseGallerySample(compact: true, renderFailure: error => Console.Error.WriteLine(error))
        .UseRender()
        .UseIOS()
        .Build()
        .RunAsync();
}
