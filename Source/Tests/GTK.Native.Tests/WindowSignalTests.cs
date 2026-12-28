using System;
using System.Threading;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gdk;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    private static void WindowSignals()
    {
        using var window = new Window();
        var handle = window.Handle;
        int maps = 0, allocations = 0, width = 0, height = 0;
        var map = new WidgetSignal(handle, "map", () => maps++);
        var allocate = new WidgetSignal(handle, rect =>
        {
            allocations++;
            width = ((int*)rect)[2];
            height = ((int*)rect)[3];
        });
        Abi.gtk_window_set_default_size(handle, 487, 303);
        window.ShowAll();
        for (int i = 0; i < 50; i++) { Abi.gtk_main_iteration_do(0); Thread.Sleep(2); }
        Check(maps == 1 && allocations > 0 && width == 487 && height == 303, "map and allocation");
        map.Disconnect(handle);
        allocate.Disconnect(handle);
        var count = allocations;
        Abi.gtk_widget_hide(handle);
        window.ShowAll();
        for (int i = 0; i < 50; i++) { Abi.gtk_main_iteration_do(0); Thread.Sleep(2); }
        Check(maps == 1 && allocations == count, "detached map and allocation");
        Console.WriteLine("GTK map, allocation and disconnect OK");
    }
}
