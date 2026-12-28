using System;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

// All calls borrow the existing GtkWindow for the duration of the call only.
internal static unsafe class WindowMetrics
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Geometry
    {
        internal int MinWidth, MinHeight, MaxWidth, MaxHeight;
        internal int BaseWidth, BaseHeight, WidthIncrement, HeightIncrement;
        internal double MinAspect, MaxAspect;
        internal int Gravity;
    }

    internal static void SetLimits(IntPtr window, int minWidth, int minHeight, int maxWidth, int maxHeight, int hints)
    {
        var geometry = new Geometry { MinWidth = minWidth, MinHeight = minHeight, MaxWidth = maxWidth, MaxHeight = maxHeight };
        Abi.gtk_window_set_geometry_hints(window, IntPtr.Zero, (IntPtr)(&geometry), hints);
    }

    internal static void Position(IntPtr window, out int x, out int y)
    {
        int left = 0, top = 0;
        Abi.gtk_window_get_position(window, (IntPtr)(&left), (IntPtr)(&top));
        x = left;
        y = top;
    }

    internal static void Size(IntPtr window, out int width, out int height)
    {
        int w = 0, h = 0;
        Abi.gtk_window_get_size(window, (IntPtr)(&w), (IntPtr)(&h));
        width = w;
        height = h;
    }

    internal static (int Width, int Height) DefaultSize(IntPtr window)
    {
        int w = 0, h = 0;
        Abi.gtk_window_get_default_size(window, (IntPtr)(&w), (IntPtr)(&h));
        return (w, h);
    }

    internal static int State(IntPtr window, int fallback = 0)
    {
        var surface = Abi.gtk_widget_get_window(window);
        return surface == IntPtr.Zero ? fallback : Abi.gdk_window_get_state(surface);
    }
}
