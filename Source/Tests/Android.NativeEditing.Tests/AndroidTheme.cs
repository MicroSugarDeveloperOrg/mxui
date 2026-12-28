using Android.OS;
using Android.Util;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Android;

internal sealed class AndroidTheme : MxuiApplication
{
    internal static void Start() => _ = ApplicationBuilder.UseMxuiApp<AndroidTheme>().UseAndroid().Build().RunAsync();
    protected override Task<bool> OnStarting() => Task.FromResult(true);
    protected override Task<bool> OnStopping() => Task.FromResult(true);
    protected override Task<bool> OnStopped() => Task.FromResult(true);

    protected override Task<IVirtualView?> OnCreating()
    {
        var checks = new ScopedThemeChecks();
        var steps = checks.Run(Check).GetEnumerator();
        var ui = new Handler(Looper.MainLooper!);
        void Next()
        {
            try
            {
                if (steps.MoveNext()) { ui.PostDelayed(Next, steps.Current); return; }
                Log.Info("ThemeCheck", "MXUI_THEME_PASS");
            }
            catch (Exception error) { Log.Error("ThemeCheck", "MXUI_THEME_FAIL " + error); }
            steps.Dispose();
            ui.Dispose();
        }
        ui.PostDelayed(Next, 500);
        return Task.FromResult<IVirtualView?>(new Window { Content = checks.Root });
    }

    private static void Check(View view, string mode)
    {
        var native = (Android.Widget.TextView)view.Handler!.PlatformView!.View!;
        var text = native.CurrentTextColor;
        var hint = native.CurrentHintTextColor;
        Log.Info("ThemeCheck", $"{view.GetType().Name} {mode} {text:X8} hint={hint:X8}");
        if (mode == "default") return;
        if (mode == "red" ? (text & 0xffffff) != 0xff0000 :
            (text & 255) > 128 != (mode == "dark") ||
            view is TextBox && (hint & 255) > 128 != (mode == "dark"))
            throw new InvalidOperationException($"Wrong {mode} colors on {view.GetType().Name}.");
    }
}
