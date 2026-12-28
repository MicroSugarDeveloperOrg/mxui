using System;
using System.Threading;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    private static void MainContext()
    {
        var thread = Thread.CurrentThread;
        bool posted = false, cancelled = false;
        int ticks = 0;
        MainLoop.Remove(MainLoop.Idle(() => { cancelled = true; return false; }));
        var worker = new Thread(() => MainLoop.Idle(() =>
        {
            posted = Thread.CurrentThread == thread;
            return false;
        }));
        worker.Start();
        worker.Join();
        Check(!posted, "idle must not run inline");
        MainLoop.Timeout(1, () => ++ticks < 2);
        PumpUntil(() => ticks == 2 && posted, "worker delivery and repeating timer");
        Check(!cancelled, "cancelled callback ran");

        using var settings = new Settings();
        bool original = settings.PreferDark;
        int changes = 0;
        Check(settings.ThemeName.Length > 0, "GTK theme name");
        settings.Observe(() => changes++);
        try
        {
            settings.PreferDark = !original;
            Check(settings.PreferDark != original && changes > 0, "GTK settings notification");
        }
        finally
        {
            settings.Dispose();
            settings.PreferDark = original;
        }
        var count = changes;
        settings.PreferDark = !original;
        settings.PreferDark = original;
        Check(changes == count, "GTK settings disconnect");
        using var window = new Window();
        using var area = new DrawingArea();
        window.Add(area);
        window.ShowAll();
        using var gestures = new Gestures(area.Handle, _ => { }, _ => { }, (_, _) => { }, () => { });
        Allocation.Apply(area.Handle, 1, 2, 113, 57);
        Check(Abi.gtk_widget_get_allocated_width(area.Handle) == 113 &&
            Abi.gtk_widget_get_allocated_height(area.Handle) == 57, "native allocation");
        gestures.Dispose();
        Console.WriteLine("GTK sources, settings, gestures and allocation OK");
    }
}
