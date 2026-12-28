using Android.App;
using Android.OS;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Android;
using MicroSugar.Mxui.Android.Rendering;
using MicroSugar.Mxui.Android.Rendering.OpenGLES;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GallerySample.Android;

/// <summary>
/// Android 平台壳。手机屏幕放不下三栏，所以固定传 compact: true，
/// 让 Shell 默认收起侧边导航（由 VM 的布尔驱动，不在 View 里判断设备）。
/// </summary>
[Activity(Label = "@string/app_name", MainLauncher = true,
    ConfigurationChanges = MicroSugar.Mxui.Android.MxuiActivity.DefaultConfigurationChanges)]
public class MainActivity : MxuiActivity
{
    private const bool EnableGpu2D = true;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        var builder = ApplicationBuilder.UseMxuiApp<GallerySampleApp>()
            .UseGallerySample(compact: true, renderFailure: error => Console.Error.WriteLine(error))
            .UseRender()
            .UseAndroid();
        if (EnableGpu2D) builder.UseNativeGPURender();
        builder.Build().RunAsync();
    }
}
