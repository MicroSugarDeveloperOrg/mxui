using MicroSugar.Mxui;
using MicroSugar.Mxui.iOS;
using MicroSugar.Mxui.iOS.Rendering;
using MicroSugar.Mxui.iOS.Rendering.Metal;
using MicroSugar.Mxui.RenderSample.Apple;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;

#if MXUI_SAMPLE_SKIA_GPU
namespace RenderSample.Skia.iOS;
#else
namespace RenderSurface.iOS;
#endif

[Register("AppDelegate")]
public sealed class AppDelegate : global::MicroSugar.Mxui.iOS.MxuiApplicationDelegate
{

    public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
    {
        RenderSampleImageExport.SnapshotBackendFactory = static () => new AppleDrawingSnapshotBackend();
        var mode = AppleRenderSampleModes.Parse(NSProcessInfo.ProcessInfo.Arguments);
        ApplicationBuilder.UseMxuiApp<RenderSampleApp>()
            .UseRenderSample(renderFailure: error => Console.Error.WriteLine(error))
            .UseAppleRenderSample(mode)
            .UseIOS()
            .Build()
            .RunAsync();
        return true;
    }
}
