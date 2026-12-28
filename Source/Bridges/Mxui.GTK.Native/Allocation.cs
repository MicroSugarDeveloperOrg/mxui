using System;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe class Allocation
{
    internal static (int Width, int Height) Size(IntPtr widget)
    {
        var rect = Bounds(widget);
        return (rect.Width, rect.Height);
    }

    internal static (int X, int Y, int Width, int Height) Bounds(IntPtr widget)
    {
        int* rect = stackalloc int[4];
        Abi.gtk_widget_get_allocation(widget, (IntPtr)rect);
        return (rect[0], rect[1], rect[2], rect[3]);
    }

    internal static bool Translate(IntPtr source, IntPtr target, int x, int y, out int tx, out int ty)
    {
        int left = 0, top = 0;
        bool valid = Abi.gtk_widget_translate_coordinates(source, target, x, y, (IntPtr)(&left), (IntPtr)(&top)) != 0;
        tx = left;
        ty = top;
        return valid;
    }

    internal static void Apply(IntPtr widget, int x, int y, int width, int height)
    {
        // GtkAllocation is a GdkRectangle of four consecutive gint fields.
        int* rect = stackalloc int[4] { x, y, width, height };
        Abi.gtk_widget_size_allocate(widget, (IntPtr)rect);
    }
}
