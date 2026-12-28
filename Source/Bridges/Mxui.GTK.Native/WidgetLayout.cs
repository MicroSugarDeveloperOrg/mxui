using System;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe class WidgetLayout
{
    internal static (int Width, int Height) Request(IntPtr widget)
    {
        int width = -1, height = -1;
        Abi.gtk_widget_get_size_request(widget, (IntPtr)(&width), (IntPtr)(&height));
        return (width, height);
    }

    internal static void Width(IntPtr widget, int width)
    {
        var request = Request(widget);
        if (width != request.Width) Abi.gtk_widget_set_size_request(widget, width, request.Height);
    }

    internal static void Height(IntPtr widget, int height)
    {
        var request = Request(widget);
        if (height != request.Height) Abi.gtk_widget_set_size_request(widget, request.Width, height);
    }

    internal static (int Width, int Height) NaturalSize(IntPtr widget)
    {
        // GtkRequisition contains two consecutive gint fields.
        int* natural = stackalloc int[2] { 0, 0 };
        Abi.gtk_widget_get_preferred_size(widget, IntPtr.Zero, (IntPtr)natural);
        return (natural[0], natural[1]);
    }

    internal static void AlignStart(IntPtr widget)
    {
        const int start = 1; // GTK_ALIGN_START
        Abi.gtk_widget_set_halign(widget, start);
        Abi.gtk_widget_set_valign(widget, start);
        Abi.gtk_widget_set_hexpand(widget, 0);
        Abi.gtk_widget_set_vexpand(widget, 0);
    }

    internal static void SetVisible(IntPtr widget, bool visible)
    {
        Abi.gtk_widget_set_no_show_all(widget, visible ? 0 : 1);
        Abi.gtk_widget_set_visible(widget, visible ? 1 : 0);
    }
}
