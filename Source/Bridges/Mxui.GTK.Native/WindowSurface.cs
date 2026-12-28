using System;

namespace MicroSugar.Mxui.GTK.Native.Gdk;

internal static unsafe class WindowSurface
{
    internal static bool TryRoot(IntPtr evt, out int x, out int y)
    {
        double rootX = 0, rootY = 0;
        bool valid = Abi.gdk_event_get_root_coords(evt, (IntPtr)(&rootX), (IntPtr)(&rootY)) != 0;
        x = (int)rootX;
        y = (int)rootY;
        return valid;
    }

    internal static void Cursor(IntPtr window, IntPtr display, string? name)
    {
        IntPtr cursor = IntPtr.Zero;
        if (name is not null)
        {
            fixed (byte* text = Utf8.Terminated(name))
                cursor = Abi.gdk_cursor_new_from_name(display, (IntPtr)text);
        }
        try { Abi.gdk_window_set_cursor(window, cursor); }
        finally { if (cursor != IntPtr.Zero) Abi.g_object_unref(cursor); }
    }

    internal static void Invalidate(IntPtr surface)
    {
        int* rect = stackalloc int[4] { 0, 0, Math.Max(1, Abi.gdk_window_get_width(surface)),
            Math.Max(1, Abi.gdk_window_get_height(surface)) };
        Abi.gdk_window_invalidate_rect(surface, (IntPtr)rect, 1);
    }
}
