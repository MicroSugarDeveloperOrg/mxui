using System;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    [LibraryImport("libgtk-3.so.0")] private static partial IntPtr gtk_drag_dest_get_target_list(IntPtr widget);
    [LibraryImport("libgtk-3.so.0")] private static partial int gtk_target_list_find(IntPtr list, IntPtr atom, out uint info);

    private static void DragTargetList()
    {
        using var window = new Window();
        using (var formats = new DragTargets(new[] { "text/plain", "application/x-mxui" }, true))
            formats.Install(window.Handle);
        var list = gtk_drag_dest_get_target_list(window.Handle);
        Check(list != IntPtr.Zero, "widget owns target list");
        uint i = 0;
        foreach (var name in new[] { "text/plain", "application/x-mxui", "UTF8_STRING" })
        {
            fixed (byte* bytes = Utf8.Terminated(name))
            {
                var atom = Abi.gdk_atom_intern((IntPtr)bytes, 1);
                Check(DragTargets.Name(atom) == name && gtk_target_list_find(list, atom, out var info) != 0 &&
                    info == i++, "ordered drag format");
            }
        }
        var id = DragSignals.Motion(window.Handle, (_, _, _, _) => true);
        Check(Abi.g_signal_handler_is_connected(window.Handle, id) != 0, "motion signal");
        DragSignals.Disconnect(window.Handle, ref id);
        DragSignals.Disconnect(window.Handle, ref id);
        Check(id == UIntPtr.Zero, "motion disconnect");
        Console.WriteLine("Drag target lifetime, MIME order, UTF8 alias and signal disconnect OK");
    }
}
