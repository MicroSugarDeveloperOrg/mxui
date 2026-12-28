using Android.App;
using Android.OS;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Android;
using MicroSugar.Mxui.Android.Rendering;
using MicroSugar.Mxui.Android.Rendering.OpenGLES;
using MicroSugar.Mxui.ContractTests;

[Activity(Name = "com.microsugar.mxui.damageprobe.FirstMeasureActivity", Exported = true)]
public sealed class FirstMeasureActivity : MxuiActivity
{
    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        var builder = ApplicationBuilder.UseMxuiApp<FirstMeasureContract>().UseRender().UseAndroid();
        if (Intent?.GetBooleanExtra("gles", false) == true) builder.UseNativeGPURender();
        builder.Build().RunAsync();
    }
}
