using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    [LibraryImport("libgtk-3.so.0")] private static partial int gtk_popover_get_pointing_to(IntPtr popover, IntPtr rect);
    [LibraryImport("libgtk-3.so.0")] private static partial int gtk_popover_get_modal(IntPtr popover);

    private static void Popovers()
    {
        static void Wait(Func<bool> done)
        {
            var start = System.Diagnostics.Stopwatch.StartNew();
            while (!done() && start.ElapsedMilliseconds < 3000)
            {
                Abi.gtk_main_iteration_do(0);
                Thread.Sleep(2);
            }
        }
        using var window = new Window();
        window.SetDefaultSize(640, 480);
        using var anchor = new Button { Label = "Open" };
        gtk_container_add(window.Handle, anchor.Handle);
        window.ShowAll();
        using var child = new Label { Text = "内容" };
        using var popover = new Popover { RelativeTo = anchor.Handle, Modal = false, Position = 3 };
        int closed = 0, draws = 0, errors = 0, before = finalized;
        Abi.g_object_weak_ref(popover.Handle, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Finalized, IntPtr.Zero);
        var closeId = popover.Connect("closed", () => closed++, _ => errors++);
        var drawId = popover.OnDraw(() => draws++, _ => errors++);
        popover.Add(child.Handle);
        child.ShowAll();
        popover.PointTo(1, 2, 12, 13);
        int* rect = stackalloc int[4];
        Check(gtk_popover_get_pointing_to(popover.Handle, (IntPtr)rect) != 0 &&
            rect[0] == 1 && rect[1] == 2 && rect[2] == 12 && rect[3] == 13, "popover bounds");
        Check(gtk_popover_get_modal(popover.Handle) == 0 && popover.Child == child.Handle, "popover child and modal");
        // Check the edge rectangle above, then draw inside a normal window with room for the arrow.
        child.SetSizeRequest(160, 64);
        popover.PointTo(312, 214, 12, 13);
        popover.Popup();
        Wait(() => draws > 0);
        Check(draws > 0, "popover drawn");
        popover.Popdown();
        Wait(() => closed == 1);
        Check(closed == 1 && errors == 0, "popover closed");
        popover.Disconnect(drawId);
        popover.Disconnect(closeId);
        popover.Hide();
        popover.Remove(child.Handle);
        popover.Dispose();
        Wait(() => finalized == before + 1);
        Check(finalized == before + 1, "deferred popover release");
        Console.WriteLine("Popover bounds, draw, close and idle release OK");
    }
}
