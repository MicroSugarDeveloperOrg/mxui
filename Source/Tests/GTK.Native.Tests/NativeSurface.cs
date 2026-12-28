using System;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gdk;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    private static void NativeSurface()
    {
        using var window = new Window();
        var handle = window.Handle;
        var screen = Abi.gdk_screen_get_default();
        var visual = Abi.gdk_screen_get_rgba_visual(screen);
        if (visual != IntPtr.Zero) Abi.gtk_widget_set_visual(handle, visual);
        Abi.gtk_window_set_default_size(handle, 492, 298);
        Abi.gtk_widget_add_events(handle, 1 << 16); // GDK_PROPERTY_CHANGE_MASK
        window.ShowAll();
        var surface = Abi.gtk_widget_get_window(handle);
        var display = Abi.gtk_widget_get_display(handle);
        Check(surface != IntPtr.Zero && display != IntPtr.Zero && display == Abi.gdk_window_get_display(surface), "surface display");
        Check(Abi.gdk_window_get_width(surface) > 0 && Abi.gdk_window_get_height(surface) > 0 &&
            Abi.gdk_window_get_scale_factor(surface) > 0, "positive surface metrics");
        WindowSurface.Cursor(surface, display, "pointer");
        WindowSurface.Cursor(surface, display, "none");
        WindowSurface.Cursor(surface, display, null);
        var accessible = Abi.gtk_widget_get_accessible(handle);
        int emitted = 0;
        var listener = new WidgetSignal(accessible, "visible-data-changed", () => emitted++);
        try
        {
            Check(!AccessibleSignals.TryEmit(accessible, "mxui-no-such-signal"), "optional ATK signal absent");
            Check(AccessibleSignals.TryEmit(accessible, "visible-data-changed") && emitted == 1, "ATK signal");
        }
        finally { listener.Disconnect(accessible); }
        Console.WriteLine("ATK signal and unavailable signal OK");
        WindowSurface.Invalidate(surface);
        using (var input = new InputWindow(handle, 1 << 8))
        {
            input.MoveResize(10, 15, 72, 50);
            input.Show();
            WindowSurface.Cursor(input.Handle, display, "pointer");
            Check(Abi.gdk_window_get_width(input.Handle) == 72 && Abi.gdk_window_get_height(input.Handle) == 50, "input dimensions");
            input.Hide();
            input.Dispose();
            Check(input.Handle == IntPtr.Zero, "input release");
        }
        int ticks = 0;
        var cancelled = MainLoop.AddTick(handle, () => { ticks += 100; return false; });
        Abi.gtk_widget_remove_tick_callback(handle, cancelled);
        Check(MainLoop.AddTick(handle, () => { ticks++; return false; }) != 0, "frame callback");
        for (int i = 0; i < 300 && ticks == 0; i++)
        {
            Abi.gtk_main_iteration_do(0);
            System.Threading.Thread.Sleep(2);
        }
        var clock = Abi.gtk_widget_get_frame_clock(handle);
        Check(ticks == 1 && clock != IntPtr.Zero && Abi.gdk_frame_clock_get_frame_time(clock) > 0, "one live frame");
        Console.WriteLine("GDK input child, cursor and frame clock OK");
        Check(Allocation.Size(handle) == (Abi.gtk_widget_get_allocated_width(handle), Abi.gtk_widget_get_allocated_height(handle)), "allocated size");
        Check(Allocation.Translate(handle, handle, 17, 31, out int x, out int y) && x == 17 && y == 31, "widget coordinates");
        if (Environment.GetEnvironmentVariable("GDK_BACKEND") == "x11")
        {
            static void Drain()
            {
                for (int i = 0; i < 60; i++)
                {
                    Abi.gtk_main_iteration_do(0);
                    System.Threading.Thread.Sleep(2);
                }
            }

            Drain();
            int messages = 0;
            using var filter = new WindowFilter(surface, message => { if (message != IntPtr.Zero) messages++; });
            window.Title = "filter attached";
            Drain();
            Check(messages > 0, "GDK window filter delivery");
            filter.Dispose();
            int detached = messages;
            window.Title = "filter detached";
            Drain();
            Check(detached == messages, "GDK window filter detached");
            Console.WriteLine($"GDK filter delivered={messages} after detach=0");
        }
        Console.WriteLine($"GDK surface={Abi.gdk_window_get_width(surface)}x{Abi.gdk_window_get_height(surface)} scale={Abi.gdk_window_get_scale_factor(surface)} native={Abi.gdk_window_has_native(surface)} rgba={visual != IntPtr.Zero} compositor={Abi.gdk_screen_is_composited(screen)} shapes={Abi.gdk_display_supports_shapes(display)} input={Abi.gdk_display_supports_input_shapes(display)}");
    }
}
