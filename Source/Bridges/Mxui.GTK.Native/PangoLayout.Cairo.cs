using System;

namespace MicroSugar.Mxui.GTK.Native;

internal sealed unsafe partial class PangoLayout
{
    internal const double Scale = 1024;
    internal enum Alignment { Left, Center, Right }
    internal IntPtr Handle => layout;

    private PangoLayout() { }

    internal static PangoLayout FromCairo(IntPtr context)
    {
        var handle = Abi.pango_cairo_create_layout(context);
        if (handle == IntPtr.Zero) throw new InvalidOperationException("Cannot create Cairo layout.");
        return new PangoLayout { layout = handle };
    }

    internal void Update(IntPtr context) => Abi.pango_cairo_update_layout(context, layout);
    internal void Show(IntPtr context) => Abi.pango_cairo_show_layout(context, layout);
    internal int LineCount => Abi.pango_layout_get_line_count(layout);
    internal bool IsEllipsized => Abi.pango_layout_is_ellipsized(layout) != 0;

    internal void SetFont(string family, double size, int weight, bool italic, int? stretch = null)
    {
        var font = Abi.pango_font_description_new();
        if (font == IntPtr.Zero) throw new InvalidOperationException("Cannot create font description.");
        try
        {
            fixed (byte* p = Utf8.Terminated(family))
                Abi.pango_font_description_set_family(font, (IntPtr)p);
            Abi.pango_font_description_set_weight(font, weight);
            Abi.pango_font_description_set_style(font, italic ? 2 : 0);
            if (stretch.HasValue) Abi.pango_font_description_set_stretch(font, stretch.Value);
            Abi.pango_font_description_set_absolute_size(font, size * Scale);
            Abi.pango_layout_set_font_description(layout, font);
        }
        finally { Abi.pango_font_description_free(font); }
    }

    internal void SetText(string text)
    {
        fixed (byte* p = Utf8.Terminated(text)) Abi.pango_layout_set_text(layout, (IntPtr)p, -1);
    }

    internal void Configure(bool wrap, Alignment alignment, bool? rtl, string? language)
    {
        Abi.pango_layout_set_wrap(layout, wrap ? 2 : 1);
        Abi.pango_layout_set_alignment(layout, (int)alignment);
        Abi.pango_layout_set_auto_dir(layout, rtl.HasValue ? 0 : 1);
        var context = Abi.pango_layout_get_context(layout);
        if (rtl.HasValue) Abi.pango_context_set_base_dir(context, rtl.Value ? 1 : 0);
        if (language != null)
            fixed (byte* p = Utf8.Terminated(language))
                Abi.pango_context_set_language(context, Abi.pango_language_from_string((IntPtr)p));
        Abi.pango_layout_context_changed(layout);
    }

    // Borrowed from the unchanged layout for the duration of a geometry query.
    internal readonly ref struct Line
    {
        private readonly IntPtr value;
        internal Line(IntPtr handle) => value = handle != IntPtr.Zero ? handle : throw new InvalidOperationException("No Pango line.");
        // Public PangoLayoutLine ABI: layout*, start, length, runs*, packed flags.
        internal int StartIndex => ((int*)(((IntPtr*)value) + 1))[0];
        internal int Length => ((int*)(((IntPtr*)value) + 1))[1];
        internal bool RightToLeft => ((*(uint*)((byte*)value + 2 * IntPtr.Size + 8) >> 1) & 7) == 1;
        internal int IndexToX(int index, bool trailing)
        {
            int x;
            Abi.pango_layout_line_index_to_x(value, index, trailing ? 1 : 0, (IntPtr)(&x));
            return x;
        }
    }

    internal Line GetLineReadonly(int index) => new(Abi.pango_layout_get_line_readonly(layout, index));

    internal Iterator Iter => new(layout);
    internal ref struct Iterator
    {
        private IntPtr iter;
        internal Iterator(IntPtr layout)
        {
            iter = Abi.pango_layout_get_iter(layout);
            if (iter == IntPtr.Zero) throw new InvalidOperationException("No Pango iterator.");
        }
        internal Line LineReadonly => new(Abi.pango_layout_iter_get_line_readonly(iter));
        internal int Baseline => Abi.pango_layout_iter_get_baseline(iter);
        internal bool NextLine() => Abi.pango_layout_iter_next_line(iter) != 0;
        internal (int X, int Y, int Width, int Height) LogicalExtents()
        {
            int* p = stackalloc int[4];
            Abi.pango_layout_iter_get_line_extents(iter, IntPtr.Zero, (IntPtr)p);
            return (p[0], p[1], p[2], p[3]);
        }
        public void Dispose()
        {
            if (iter != IntPtr.Zero) Abi.pango_layout_iter_free(iter);
            iter = IntPtr.Zero;
        }
    }
}
