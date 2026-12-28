using System.Diagnostics;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.GTK4.Rendering;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class ScopedThemeTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void NativeColorsFollowTheirArea()
    {
        if (!OperatingSystem.IsLinux() || (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))))
            Assert.Inconclusive("Requires Linux GTK and a display.");
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("No GTK4 display.");
        var previous = MxuiApplication.SharedApplication;
        try
        {
            var app = ApplicationBuilder.UseMxuiApp<RenderSampleApp>().UseRender().UseGTK4().Build();
            app.ExitMode = AppExitMode.Never;
            var checks = new ScopedThemeChecks();
            using var window = new Window { Title = "Scoped theme GTK4", Content = checks.Root, Width = 440, Height = 340 };
            window.Show();
            foreach (var delay in checks.Run(Check)) Pump(delay);
            if (Environment.GetEnvironmentVariable("MXUI_THEME_CAPTURE") == "1")
            {
                Pump(4500);
                foreach (var view in checks.InteractiveControls())
                    gtk_widget_set_sensitive(((Gtk.Widget)view.Handler!.PlatformView!.View!).Handle.DangerousGetHandle(), 0);
                Pump(2000);
            }
            window.Close();
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    private static void Pump(int delay)
    {
        var timer = Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < delay)
        {
            for (var i = 0; i < 100 && GLib.MainContext.Default().Pending(); i++) GLib.MainContext.Default().Iteration(false);
            Thread.Sleep(2);
        }
    }

    private static void Check(View view, string mode)
    {
        var widget = ((Gtk.Widget)view.Handler!.PlatformView!.View!).Handle.DangerousGetHandle();
        var context = gtk_widget_get_style_context(widget);
        if (mode == "default")
        {
            Assert.AreEqual(0, gtk_style_context_has_class(context, "mxui-scoped"));
            return;
        }
        gtk_style_context_get_color(context, out var color);
        Console.WriteLine($"{view.GetType().Name} {mode} {color.R} {color.G} {color.B}");
        Assert.IsTrue(mode switch
        {
            "dark" => color.G > .65,
            "red" => color.R > .9 && color.G < .1,
            _ => color.G < .4
        }, $"{view.GetType().Name}: {mode}");
    }

    [DllImport("libgtk-4.so.1")] private static extern void gtk_widget_set_sensitive(IntPtr widget, int sensitive);
    [StructLayout(LayoutKind.Sequential)]
    private struct Rgba { public float R, G, B, A; }
    [DllImport("libgtk-4.so.1")] private static extern IntPtr gtk_widget_get_style_context(IntPtr widget);
    [DllImport("libgtk-4.so.1")] private static extern int gtk_style_context_has_class(IntPtr context, string name);
    [DllImport("libgtk-4.so.1")] private static extern void gtk_style_context_get_color(IntPtr context, out Rgba color);
}
