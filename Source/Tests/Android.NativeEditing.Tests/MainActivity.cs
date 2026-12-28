using Android.App;
using Android.OS;
using Android.Util;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Android;

[Activity(Name = "com.microsugar.mxui.nativeediting.MainActivity", MainLauncher = true, Exported = true)]
public sealed class MainActivity : MxuiActivity
{
    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        if (Intent?.GetStringExtra("theme") == "1")
        {
            AndroidTheme.Start();
            return;
        }
        if (Intent?.GetStringExtra("lifetime") is { } mode && mode is "software" or "gles")
        {
            AndroidLifetime.Start(mode);
            return;
        }
        ApplicationBuilder.UseMxuiApp<NativeEditingChecks.TestApplication>().UseAndroid().Build();
        var box = new TextBox();
        var editor = (Android.Widget.EditText)box.Handler!.PlatformView!.View!;
        SetContentView(editor);
        editor.RequestFocus();
        editor.Post(() =>
        {
            try
            {
                NativeEditingChecks.Run(box, () => editor.SetSelection(3, 1), s => Log.Info("MxuiEdit", s));
                Log.Info("MxuiEdit", "PASS");
            }
            catch (Exception e) { Log.Error("MxuiEdit", "FAIL " + e); }
            finally { FinishAndRemoveTask(); }
        });
    }
}
