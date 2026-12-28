using System;

namespace MicroSugar.Mxui.GTK.Native;

// gtk_widget_create_pango_layout gives the caller a full reference. The context
// is borrowed, while the font description and iterator are independent copies.
internal sealed unsafe partial class PangoLayout : IDisposable
{
    private IntPtr layout;

    internal PangoLayout(IntPtr widget)
    {
        layout = Abi.gtk_widget_create_pango_layout(widget, IntPtr.Zero);
        if (layout == IntPtr.Zero) throw new InvalidOperationException("Cannot create Pango layout.");
    }

    internal void SetFont(string theme, string? family, double size, int weight, bool italic)
    {
        IntPtr font;
        fixed (byte* p = Utf8.Terminated(theme))
            font = Abi.pango_font_description_from_string((IntPtr)p);
        if (font == IntPtr.Zero) throw new InvalidOperationException("Invalid Pango font description.");
        try
        {
            if (family != null)
            {
                fixed (byte* p = Utf8.Terminated(family))
                    Abi.pango_font_description_set_family(font, (IntPtr)p);
            }
            Abi.pango_font_description_set_absolute_size(font, size);
            Abi.pango_font_description_set_weight(font, weight);
            Abi.pango_font_description_set_style(font, italic ? 2 : 0); // ITALIC / NORMAL
            Abi.pango_layout_set_font_description(layout, font);
        }
        finally { Abi.pango_font_description_free(font); }
    }

    internal void SetText(string text, bool wrap, bool? rtl)
    {
        fixed (byte* p = Utf8.Terminated(text)) Abi.pango_layout_set_text(layout, (IntPtr)p, -1);
        Abi.pango_layout_set_wrap(layout, wrap ? 2 : 1); // WORD_CHAR / CHAR
        Abi.pango_layout_set_auto_dir(layout, rtl.HasValue ? 0 : 1);
        if (rtl.HasValue)
            Abi.pango_context_set_base_dir(Abi.pango_layout_get_context(layout), rtl.Value ? 1 : 0);
        Abi.pango_layout_context_changed(layout);
    }

    internal int Width { set => Abi.pango_layout_set_width(layout, value); }
    internal int Height { set => Abi.pango_layout_set_height(layout, value); }
    // Both GtkLabel and the scratch layout retain the list. Insertion transfers
    // ownership of the attribute. Older Pango uses natural lines for both.
    internal static void SetLineHeight(IntPtr target, int units, bool label)
    {
        if (Abi.pango_version() < 15000) return;
        var list = units > 0 ? Abi.pango_attr_list_new() : IntPtr.Zero;
        try
        {
            if (list != IntPtr.Zero)
                Abi.pango_attr_list_insert(list, Abi.pango_attr_line_height_new_absolute(units));
            if (label) Abi.gtk_label_set_attributes(target, list);
            else Abi.pango_layout_set_attributes(target, list);
        }
        finally
        {
            if (list != IntPtr.Zero) Abi.pango_attr_list_unref(list);
        }
    }

    internal void SetLineHeight(int units) => SetLineHeight(layout, units, label: false);
    internal void EllipsizeEnd() => Abi.pango_layout_set_ellipsize(layout, 3);

    internal int FirstLineHeight()
    {
        if (Abi.pango_layout_get_line_count(layout) == 0) return 0;
        var iter = Abi.pango_layout_get_iter(layout);
        try
        {
            int* logical = stackalloc int[4]; // PangoRectangle { x, y, width, height }
            Abi.pango_layout_iter_get_line_extents(iter, IntPtr.Zero, (IntPtr)logical);
            return logical[3];
        }
        finally { Abi.pango_layout_iter_free(iter); }
    }

    internal void GetPixelSize(out int width, out int height)
    {
        int w, h;
        Abi.pango_layout_get_pixel_size(layout, (IntPtr)(&w), (IntPtr)(&h));
        width = w;
        height = h;
    }

    public void Dispose()
    {
        if (layout != IntPtr.Zero) Abi.g_object_unref(layout);
        layout = IntPtr.Zero;
    }
}
