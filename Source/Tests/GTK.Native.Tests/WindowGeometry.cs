using System;
using System.Runtime.InteropServices;
using System.Threading;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    [LibraryImport("libgtk-3.so.0")] private static partial int gtk_window_get_accept_focus(IntPtr window);
    private static void WindowGeometry()
    {
        using var window = new Window();
        var handle = window.Handle;
        Check(WindowMetrics.State(handle, 53) == 53, "unrealized state");
        window.SetDefaultSize(640, 480);
        Check(WindowMetrics.DefaultSize(handle) == (640, 480), "window defaults");
        WindowMetrics.SetLimits(handle, 320, 240, 700, 500, 6);
        Abi.gtk_window_set_decorated(handle, 0);
        Abi.gtk_window_set_resizable(handle, 1);
        Abi.gtk_window_set_focus_on_map(handle, 0);
        Abi.gtk_window_set_accept_focus(handle, 0);
        Abi.gtk_window_set_skip_taskbar_hint(handle, 1);
        Check(Abi.gtk_window_get_decorated(handle) == 0 && Abi.gtk_window_get_resizable(handle) != 0 &&
            Abi.gtk_window_get_focus_on_map(handle) == 0 && gtk_window_get_accept_focus(handle) == 0 &&
            Abi.gtk_window_get_skip_taskbar_hint(handle) != 0, "native window flags");
        Abi.gtk_window_move(handle, 61, 73);
        window.ShowAll();
        for (int i = 0; i < 50; i++) { Abi.gtk_main_iteration_do(0); Thread.Sleep(2); }
        WindowMetrics.Size(handle, out int width, out int height);
        WindowMetrics.Position(handle, out int x, out int y);
        Check(width == 640 && height == 480, "mapped size");
        Abi.gtk_window_set_accept_focus(handle, 1);
        Check(gtk_window_get_accept_focus(handle) != 0, "mapped activation");
        Console.WriteLine($"Window flags, geometry and activation OK {width}x{height} at {x},{y}");
    }
}
