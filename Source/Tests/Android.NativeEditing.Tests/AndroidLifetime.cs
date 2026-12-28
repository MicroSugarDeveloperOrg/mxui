using Android.OS;
using Android.Util;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Android;
using MicroSugar.Mxui.Android.Rendering;
using MicroSugar.Mxui.Android.Rendering.OpenGLES;

// adb shell am start -n com.microsugar.mxui.nativeediting/.MainActivity --es lifetime software (or gles)
internal sealed class AndroidLifetime : MxuiApplication
{
    internal static void Start(string mode)
    {
        var builder = ApplicationBuilder.UseMxuiApp<AndroidLifetime>().UseRender().UseAndroid();
        if (mode == "gles") builder.UseNativeGPURender();
        _ = builder.Build().RunAsync();
    }

    protected override Task<bool> OnStarting() => Task.FromResult(true);
    protected override Task<bool> OnStopping() => Task.FromResult(true);
    protected override Task<bool> OnStopped() => Task.FromResult(true);

    protected override Task<IVirtualView?> OnCreating()
    {
        var panel = new StackPanel();
        var ui = new Handler(Looper.MainLooper!);
        var steps = new ViewLifetimeChecks(panel, Watch, Collect, s => Log.Info("Lifetime", s)).Run().GetEnumerator();
        void Next()
        {
            try
            {
                if (steps.MoveNext()) { ui.PostDelayed(Next, steps.Current); return; }
                CheckTheme(panel);
                Log.Info("Lifetime", "MXUI_LIFETIME_PASS");
            }
            catch (Exception error) { Log.Error("Lifetime", "MXUI_LIFETIME_FAIL " + error); }
            steps.Dispose();
            ui.Dispose();
        }
        ui.PostDelayed(Next, 500);
        return Task.FromResult<IVirtualView?>(new Window { Content = panel });
    }

    private static Func<bool> Watch(object view)
    {
        var reference = new Java.Lang.Ref.WeakReference((Android.Views.View)view);
        return () => reference.Get() != null;
    }

    private static void Collect()
    {
        Java.Lang.JavaSystem.Gc();
        Java.Lang.JavaSystem.RunFinalization();
    }

    private void CheckTheme(StackPanel panel)
    {
        RequestedThemeVariant = ThemeVariant.Light;
        using var text = new TextBlock { Text = "theme" };
        panel.Children.Add(text);
        var native = (Android.Widget.TextView)text.Handler!.PlatformView!.View!;
        var light = native.CurrentTextColor;
        GC.Collect();
        GC.WaitForPendingFinalizers();
        RequestedThemeVariant = ThemeVariant.Dark;
        var dark = native.CurrentTextColor;
        RequestedThemeVariant = ThemeVariant.Light;
        Log.Info("Lifetime", $"text colors {light:X8} {dark:X8} {native.CurrentTextColor:X8}");
        panel.Children.Remove(text);
        if (light == dark || light != native.CurrentTextColor)
            throw new InvalidOperationException("Live text did not follow the theme.");
    }
}
