using System;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gdk;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    [LibraryImport("libgdk-3.so.0")] private static partial IntPtr gdk_event_new(int eventType);
    [LibraryImport("libgdk-3.so.0")] private static partial void gdk_event_free(IntPtr ev);

    private static void NativePointer()
    {
        var scroll = gdk_event_new(31); // GDK_SCROLL
        try
        {
            var snapshot = new EventScroll(scroll);
            Check(snapshot.Direction == 0 && snapshot.DeltaX == 0 && snapshot.DeltaY == 0, "initial scroll event");
            var pointer = new PointerEvent(scroll);
            Check(pointer.X == 0 && pointer.Y == 0 && pointer.Time == 0, "scroll origin");
        }
        finally { gdk_event_free(scroll); }

        using var area = new DrawingArea();
        var signal = new EventSignal(area.Handle, "motion-notify-event", _ => false);
        var id = signal.Id;
        Check(Abi.g_signal_handler_is_connected(area.Handle, id) != 0, "event handler connected");
        signal.Disconnect(area.Handle);
        signal.Disconnect(area.Handle);
        Check(Abi.g_signal_handler_is_connected(area.Handle, id) == 0, "event handler detached once");
        Console.WriteLine("GDK scroll snapshot and native event lifetime OK");
    }
}
