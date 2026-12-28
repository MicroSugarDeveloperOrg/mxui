using System;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    private static void MonitorGeometry()
    {
        var display = GdkDisplay.Default ?? throw new InvalidOperationException("Missing display");
        Check(display.NMonitors >= 1, "monitor enumeration");
        using var watch = new MonitorWatch(() => { }, () => { }, () => { });
        using var window = new Window();
        window.ShowAll();
        var surface = Abi.gtk_widget_get_window(window.Handle);
        var monitor = display.GetMonitorAtWindow(surface) ?? throw new InvalidOperationException("Missing monitor");
        var bounds = monitor.Geometry;
        Check(bounds.Width > 0 && bounds.Height > 0 && monitor.ScaleFactor >= 1, "GDK geometry");
        Check(monitor.Workarea.Width > 0, "monitor workarea");
        watch.Dispose();
        Console.WriteLine($"Monitor {monitor.Manufacturer} {monitor.Model} {bounds.Width}x{bounds.Height} @{monitor.ScaleFactor}");
    }
}
