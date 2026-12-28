using Android.App;
using Android.OS;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Android;
using MicroSugar.Mxui.Android.Rendering;

namespace MxuiProject.Android;

[Activity(Label = "MxuiProject", MainLauncher = true, ConfigurationChanges = MxuiActivity.DefaultConfigurationChanges)]
public sealed class MainActivity : MxuiActivity
{
    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        _ = global::MxuiProject.Android.PlatformStartup.Configure(ApplicationBuilder.UseMxuiApp<MxuiProject.App>()).Build().RunAsync();
    }
}
