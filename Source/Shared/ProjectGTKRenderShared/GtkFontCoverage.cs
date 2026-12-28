using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using MicroSugar.Mxui.Typography;

#if MXUI_GTK4_CAIRO
namespace MicroSugar.Mxui.GTK4.Rendering;
internal sealed partial class Gtk4DrawingSession : IFontCoverage
#else
namespace MicroSugar.Mxui.GTK.Rendering;
internal sealed partial class GtkDrawingSession : IFontCoverage
#endif
{
    internal static readonly IFontCoverage DetachedCoverage = new ProbeFontCoverage(ProbeGlyph);

    public FontLookupStatus GetGlyph(FontDescriptor face, int codePoint, out ushort glyphIndex)
    {
        CheckAccess();
        return FontCoverageSearch.GetGlyph(face, codePoint, out glyphIndex, ProbeGlyph);
    }

    public FontLookupStatus MatchCharacter(FontDescriptor request, int codePoint, out FontMatch? match, CultureInfo? culture = null)
    {
        CheckAccess();
        return FontCoverageSearch.Match(request, codePoint, out match, culture, ProbeGlyph);
    }

    private static unsafe FontLookupStatus ProbeGlyph(FontDescriptor face, int scalar, CultureInfo? culture,
        out ushort glyph, out FontDescriptor actual)
    {
        glyph = 0;
        actual = face;
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) return FontLookupStatus.Unavailable;
        string family = "Sans";
        if (culture is null && !face.Family.IsSystem)
        {
            var (source, asset) = FontFamilyResolver.Candidates(face).FirstOrDefault();
            if (source.Identifier is null) return FontLookupStatus.Missing;
            if (asset is not null) _ = GtkFonts.FamilyList(face); // register the embedded file with Fontconfig
            family = asset?.FamilyName ?? source.Identifier;
            if (family.Contains(',')) return FontLookupStatus.Unavailable;
        }

        IntPtr context = default, description = default, set = default, font = default, resolved = default;
        try
        {
            var map = PangoApi.pango_cairo_font_map_get_default();
            if (map == IntPtr.Zero) return FontLookupStatus.Unavailable;
            context = PangoApi.pango_font_map_create_context(map);
            description = PangoApi.pango_font_description_new();
            if (context == IntPtr.Zero || description == IntPtr.Zero) return FontLookupStatus.Unavailable;
            fixed (byte* name = Encoding.UTF8.GetBytes(family + "\0"))
                PangoApi.pango_font_description_set_family(description, name);
            PangoApi.pango_font_description_set_weight(description, face.Weight.ToOpenTypeWeight());
            PangoApi.pango_font_description_set_style(description, face.Style == FontStyle.Italic ? 2 : 0);
            PangoApi.pango_font_description_set_stretch(description, (int)face.Stretch - 1);
            PangoApi.pango_font_description_set_absolute_size(description, face.FontSize * 1024);
            if (culture is null)
                font = PangoApi.pango_font_map_load_font(map, context, description);
            else
            {
                fixed (byte* language = Encoding.UTF8.GetBytes(culture.Name + "\0"))
                    set = PangoApi.pango_font_map_load_fontset(map, context, description, PangoApi.pango_language_from_string(language));
                if (set != IntPtr.Zero) font = PangoApi.pango_fontset_get_font(set, (uint)scalar);
            }
            if (font == IntPtr.Zero) return FontLookupStatus.Missing;
            resolved = PangoApi.pango_font_describe(font);
            if (resolved == IntPtr.Zero) return FontLookupStatus.Unavailable;
            var ptr = PangoApi.pango_font_description_get_family(resolved);
            if (ptr == null) return FontLookupStatus.Unavailable;
            var length = 0;
            while (ptr[length] != 0) length++;
            var nameFound = Encoding.UTF8.GetString(ptr, length);
            if (culture is null && !face.Family.IsSystem && !family.Equals(nameFound, StringComparison.OrdinalIgnoreCase)
                && family.ToLowerInvariant() is not ("sans" or "sans-serif" or "serif" or "monospace"))
                return FontLookupStatus.Missing; // Pango silently substitutes an unknown family
            var hb = PangoApi.pango_font_get_hb_font(font);
            if (hb == IntPtr.Zero) return FontLookupStatus.Unavailable;
            if (PangoApi.hb_font_get_nominal_glyph(hb, (uint)scalar, out var id) == 0 || id == 0)
                return FontLookupStatus.Missing;
            if (id > ushort.MaxValue) return FontLookupStatus.Unavailable;
            glyph = (ushort)id;
            actual = face.WithFamily(FontFamily.Installed(nameFound));
            return FontLookupStatus.Found;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return FontLookupStatus.Unavailable;
        }
        finally
        {
            if (resolved != IntPtr.Zero) PangoApi.pango_font_description_free(resolved);
            if (font != IntPtr.Zero) PangoApi.g_object_unref(font);
            if (set != IntPtr.Zero) PangoApi.g_object_unref(set);
            if (description != IntPtr.Zero) PangoApi.pango_font_description_free(description);
            if (context != IntPtr.Zero) PangoApi.g_object_unref(context);
        }
    }

    private static unsafe class PangoApi
    {
        [DllImport("libpangocairo-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr pango_cairo_font_map_get_default();
        [DllImport("libpango-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr pango_font_map_create_context(IntPtr map);
        [DllImport("libpango-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr pango_font_description_new();
        [DllImport("libpango-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void pango_font_description_set_family(IntPtr desc, byte* name);
        [DllImport("libpango-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void pango_font_description_set_weight(IntPtr desc, int weight);
        [DllImport("libpango-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void pango_font_description_set_style(IntPtr desc, int style);
        [DllImport("libpango-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void pango_font_description_set_stretch(IntPtr desc, int stretch);
        [DllImport("libpango-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void pango_font_description_set_absolute_size(IntPtr desc, double size);
        [DllImport("libpango-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr pango_font_map_load_font(IntPtr map, IntPtr context, IntPtr desc);
        [DllImport("libpango-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr pango_font_map_load_fontset(IntPtr map, IntPtr context, IntPtr desc, IntPtr language);
        [DllImport("libpango-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr pango_language_from_string(byte* language);
        [DllImport("libpango-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr pango_fontset_get_font(IntPtr set, uint scalar);
        [DllImport("libpango-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr pango_font_describe(IntPtr font);
        [DllImport("libpango-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern byte* pango_font_description_get_family(IntPtr desc);
        [DllImport("libpango-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr pango_font_get_hb_font(IntPtr font);
        [DllImport("libharfbuzz.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int hb_font_get_nominal_glyph(IntPtr font, uint scalar, out uint glyph);
        [DllImport("libpango-1.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void pango_font_description_free(IntPtr desc);
        [DllImport("libgobject-2.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void g_object_unref(IntPtr obj);
    }
}
