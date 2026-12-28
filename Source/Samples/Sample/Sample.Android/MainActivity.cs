using Android.App;
using Android.Content.PM;
using Android.OS;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Android;
using SampleCore;

namespace Sample.Android;

// configChanges="uiMode"：系统主题切换时不让系统重建 Activity，
// 系统主题由框架 Application 回调监听，无需 Activity 手动转发。
[Activity(Label = "@string/app_name", MainLauncher = true,
    ConfigurationChanges = MicroSugar.Mxui.Android.MxuiActivity.DefaultConfigurationChanges)]
public class MainActivity : MxuiActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // 初始化 Mxui 框架
        ApplicationBuilder.UseMxuiApp<MxuiApp>()
                          .UseAndroid()
                          .Build()
                          .RunAsync();
    }

}
