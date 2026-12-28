using System;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    [LibraryImport("libgtk-3.so.0")] private static partial void gtk_adjustment_configure(IntPtr adjustment,
        double value, double lower, double upper, double step, double pageIncrement, double pageSize);
    [LibraryImport("libgtk-3.so.0")] private static partial void gtk_scrolled_window_get_policy(IntPtr scroller,
        out int x, out int y);

    private static void Scrolling()
    {
        using var window = new Window();
        using var scroll = new ScrolledWindow();
        gtk_container_add(window.Handle, scroll.Handle);
        scroll.SetPolicy(0, 2);
        gtk_scrolled_window_get_policy(scroll.Handle, out int x, out int y);
        Check(x == 0 && y == 2, "scroll policies");
        int allocation = 0, map = 0, changes = 0, errors = 0;
        void Observe() => scroll.Observe(() => allocation++, () => map++, () => changes++, _ => errors++);
        Observe();
        window.ShowAll();
        Check(allocation > 0 && map == 1, "scroll allocate and map");
        var h = Abi.gtk_scrolled_window_get_hadjustment(scroll.Handle);
        var v = Abi.gtk_scrolled_window_get_vadjustment(scroll.Handle);
        gtk_adjustment_configure(h, 0, 0, 100, 1, 10, 20);
        gtk_adjustment_configure(v, 0, 0, 200, 1, 10, 30);
        Observe();
        changes = 0;
        scroll.Horizontal = 120;
        scroll.Vertical = 15.5;
        scroll.Vertical = 15.5;
        Check(scroll.Horizontal == 80 && scroll.Vertical == 15.5 && changes == 2, "scroll clamp, notify once");
        scroll.StopObserving();
        scroll.StopObserving();
        scroll.Horizontal = 0;
        Check(changes == 2 && errors == 0, "scroll disconnect");
        Observe();
        scroll.Dispose();
        Abi.gtk_adjustment_set_value(h, 7);
        Check(changes == 2, "scroll release with live parent");
        Console.WriteLine("ScrolledWindow map, policy, clamp, replace observers and disconnect OK");
    }
}
