using System.Runtime.InteropServices;

#if MXUI_GTK4_CAIRO
namespace MicroSugar.Mxui.GTK4.Rendering;
#else
namespace MicroSugar.Mxui.GTK.Rendering;
#endif

/// <summary>Borrow read-only Pango lines for drawing and inspecting shaped glyphs.</summary>
internal static class GtkPangoDrawing
{
    internal static (double Top, double Height, double Baseline) GetLineBox(
        int index, double nativeTop, double nativeHeight, double nativeBaseline, double? requestedHeight)
    {
        var height = requestedHeight ?? nativeHeight;
        var top = requestedHeight.HasValue ? index * height : Math.Max(0, nativeTop);
        // Fallback fonts can have different logical extents on successive lines.
        // Place explicit line boxes independently of those extents, as DrawLine
        // uses this baseline for both ink and the geometry used by hit testing.
        var baseline = requestedHeight.HasValue
            ? top + nativeBaseline - nativeTop + (height - nativeHeight) / 2
            : nativeBaseline;
        return (top, height, Math.Max(top, Math.Min(top + height, baseline)));
    }

    internal static void DrawLine(IntPtr cairo, IntPtr layout, int index, bool path = false)
    {
        var windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        var mac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
        var line = ReadLine(layout, index, windows, mac);
        if(path){if(windows)PathWindows(cairo,line);else if(mac)PathMac(cairo,line);else PathLinux(cairo,line);return;}
        if (windows) ShowWindows(cairo, line);
        else if (mac) ShowMac(cairo, line);
        else ShowLinux(cairo, line);
    }

    internal static bool HasColorGlyphs(IntPtr layout, int lineCount)
    {
        // PangoGlyphInfo contains the glyph id, three geometry units and PangoGlyphVisAttr.
        const int glyphInfoSize = 5 * sizeof(int);
        const int visibilityAttributesOffset = 4 * sizeof(int);
        var windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        var mac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
        var colorFlag = BitConverter.IsLittleEndian ? 1 << 1 : 1 << 30;
        for (var index = 0; index < lineCount; index++)
        {
            var line = Marshal.PtrToStructure<LayoutLineHeader>(ReadLine(layout, index, windows, mac));
            for (var run = line.Runs; run != IntPtr.Zero; run = Marshal.ReadIntPtr(run, IntPtr.Size))
            {
                // GSList.data is a PangoGlyphItem, whose second field is its glyph string.
                var item = Marshal.ReadIntPtr(run);
                var glyphs = Marshal.PtrToStructure<GlyphStringHeader>(Marshal.ReadIntPtr(item, IntPtr.Size));
                for (var glyph = 0; glyph < glyphs.Count; glyph++)
                {
                    var flags = Marshal.ReadInt32(glyphs.Info, glyph * glyphInfoSize + visibilityAttributesOffset);
                    if ((flags & colorFlag) != 0) return true;
                }
            }
        }
        return false;
    }

    private static IntPtr ReadLine(IntPtr layout, int index, bool windows, bool mac)
    {
        var line = windows ? LineWindows(layout, index) : mac ? LineMac(layout, index) : LineLinux(layout, index);
        return line != IntPtr.Zero ? line : throw new InvalidOperationException("Pango line is unavailable.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct LayoutLineHeader
    {
        public readonly IntPtr Layout;
        public readonly int StartIndex, Length;
        public readonly IntPtr Runs;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct GlyphStringHeader
    {
        public readonly int Count;
        public readonly IntPtr Info;
    }

    /// <summary>Whole-layout typography and script-specific language share one owned attribute list.</summary>
    internal static void ApplyTypography(IntPtr layout, MicroSugar.Mxui.Typography.FontDescriptor style,
        string content, string? language)
    {
        int offset = 0;
        var first = string.IsNullOrEmpty(language) ? NextHan(content, 0, ref offset) : content.Length;
        if (first == content.Length && style.LetterSpacing == 0 && style.Features.Count == 0) return;
        var api = PangoAttributes.Instance;
        var list = api.ListNew();
        var features = IntPtr.Zero;
        try
        {
            // The layout uses absolute pixel sizes, so one pixel is PANGO_SCALE units.
            if (style.LetterSpacing != 0) api.Insert(list, api.LetterSpacing((int)Math.Round(style.LetterSpacing * 1024)));
            if (style.Features.Count > 0)
            {
                var text = System.Text.Encoding.UTF8.GetBytes(style.Features.ToCss());
                var bytes = new byte[text.Length + 1]; // zero terminator
                Buffer.BlockCopy(text, 0, bytes, 0, text.Length);
                features = Marshal.AllocHGlobal(bytes.Length);
                Marshal.Copy(bytes, 0, features, bytes.Length);
                api.Insert(list, api.FontFeatures(features));
            }
            if (first < content.Length)
            {
                // Pango indexes UTF-8 bytes, including when a supplementary scalar spans two UTF-16 units.
                var chinese = api.ChineseLanguage();
                while (first < content.Length)
                {
                    var start = offset;
                    do
                    {
                        var pair = char.IsSurrogatePair(content, first);
                        offset += pair ? 4 : 3;
                        first += pair ? 2 : 1;
                    }
                    while (first < content.Length && IsHan(content, first));
                    api.InsertLanguage(list, chinese, start, offset);
                    first = NextHan(content, first, ref offset);
                }
            }
            api.SetAttributes(layout, list);
        }
        finally { api.Unref(list); if (features != IntPtr.Zero) Marshal.FreeHGlobal(features); }
    }

    /// <summary>Standard TextOptions as the layout context's Cairo font options (antialias, hint style, hint metrics);
    /// default options remove the override. Pango re-shapes the layout on its next use.</summary>
    internal static void ApplyTextOptions(IntPtr layout, MicroSugar.Mxui.Media.DrawingTextOptions options)
    {
        var api = PangoFontOptions.Instance;
        var context = api.LayoutContext(layout);
        if (options.IsDefault) { api.ContextSetOptions(context, IntPtr.Zero); api.LayoutChanged(layout); return; }
        var cairoOptions = api.Create();
        try
        {
            api.SetAntialias(cairoOptions, options.Rendering switch { MicroSugar.Mxui.Media.TextRenderingMode.Alias => 1, MicroSugar.Mxui.Media.TextRenderingMode.Antialias => 2, MicroSugar.Mxui.Media.TextRenderingMode.SubpixelAntialias => 3, _ => 0 });
            api.SetHintStyle(cairoOptions, options.Hinting switch { MicroSugar.Mxui.Media.TextHintingMode.None => 1, MicroSugar.Mxui.Media.TextHintingMode.Light => 2, MicroSugar.Mxui.Media.TextHintingMode.Strong => 4, _ => 0 });
            api.SetHintMetrics(cairoOptions, options.Baseline switch { MicroSugar.Mxui.Media.BaselinePixelAlignment.Unaligned => 1, MicroSugar.Mxui.Media.BaselinePixelAlignment.Aligned => 2, _ => 0 });
            api.ContextSetOptions(context, cairoOptions); // copied by Pango
        }
        finally { api.Destroy(cairoOptions); }
        api.LayoutChanged(layout);
    }

    private sealed class PangoFontOptions
    {
        internal static readonly PangoFontOptions Instance = new();
        private readonly int _os = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? 0 : RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? 1 : 2;
        internal IntPtr Create() => _os == 0 ? CreateW() : _os == 1 ? CreateM() : CreateL();
        internal void Destroy(IntPtr o) { if (_os == 0) DestroyW(o); else if (_os == 1) DestroyM(o); else DestroyL(o); }
        internal void SetAntialias(IntPtr o, int v) { if (_os == 0) AntialiasW(o, v); else if (_os == 1) AntialiasM(o, v); else AntialiasL(o, v); }
        internal void SetHintStyle(IntPtr o, int v) { if (_os == 0) HintStyleW(o, v); else if (_os == 1) HintStyleM(o, v); else HintStyleL(o, v); }
        internal void SetHintMetrics(IntPtr o, int v) { if (_os == 0) HintMetricsW(o, v); else if (_os == 1) HintMetricsM(o, v); else HintMetricsL(o, v); }
        internal IntPtr LayoutContext(IntPtr l) => _os == 0 ? ContextW(l) : _os == 1 ? ContextM(l) : ContextL(l);
        internal void LayoutChanged(IntPtr l) { if (_os == 0) ChangedW(l); else if (_os == 1) ChangedM(l); else ChangedL(l); }
        internal void ContextSetOptions(IntPtr c, IntPtr o) { if (_os == 0) SetOptionsW(c, o); else if (_os == 1) SetOptionsM(c, o); else SetOptionsL(c, o); }
        [DllImport("libcairo-2.dll", EntryPoint = "cairo_font_options_create", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr CreateW();
        [DllImport("libcairo.2.dylib", EntryPoint = "cairo_font_options_create", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr CreateM();
        [DllImport("libcairo.so.2", EntryPoint = "cairo_font_options_create", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr CreateL();
        [DllImport("libcairo-2.dll", EntryPoint = "cairo_font_options_destroy", CallingConvention = CallingConvention.Cdecl)] private static extern void DestroyW(IntPtr options);
        [DllImport("libcairo.2.dylib", EntryPoint = "cairo_font_options_destroy", CallingConvention = CallingConvention.Cdecl)] private static extern void DestroyM(IntPtr options);
        [DllImport("libcairo.so.2", EntryPoint = "cairo_font_options_destroy", CallingConvention = CallingConvention.Cdecl)] private static extern void DestroyL(IntPtr options);
        [DllImport("libcairo-2.dll", EntryPoint = "cairo_font_options_set_antialias", CallingConvention = CallingConvention.Cdecl)] private static extern void AntialiasW(IntPtr options, int value);
        [DllImport("libcairo.2.dylib", EntryPoint = "cairo_font_options_set_antialias", CallingConvention = CallingConvention.Cdecl)] private static extern void AntialiasM(IntPtr options, int value);
        [DllImport("libcairo.so.2", EntryPoint = "cairo_font_options_set_antialias", CallingConvention = CallingConvention.Cdecl)] private static extern void AntialiasL(IntPtr options, int value);
        [DllImport("libcairo-2.dll", EntryPoint = "cairo_font_options_set_hint_style", CallingConvention = CallingConvention.Cdecl)] private static extern void HintStyleW(IntPtr options, int value);
        [DllImport("libcairo.2.dylib", EntryPoint = "cairo_font_options_set_hint_style", CallingConvention = CallingConvention.Cdecl)] private static extern void HintStyleM(IntPtr options, int value);
        [DllImport("libcairo.so.2", EntryPoint = "cairo_font_options_set_hint_style", CallingConvention = CallingConvention.Cdecl)] private static extern void HintStyleL(IntPtr options, int value);
        [DllImport("libcairo-2.dll", EntryPoint = "cairo_font_options_set_hint_metrics", CallingConvention = CallingConvention.Cdecl)] private static extern void HintMetricsW(IntPtr options, int value);
        [DllImport("libcairo.2.dylib", EntryPoint = "cairo_font_options_set_hint_metrics", CallingConvention = CallingConvention.Cdecl)] private static extern void HintMetricsM(IntPtr options, int value);
        [DllImport("libcairo.so.2", EntryPoint = "cairo_font_options_set_hint_metrics", CallingConvention = CallingConvention.Cdecl)] private static extern void HintMetricsL(IntPtr options, int value);
        [DllImport("libpango-1.0-0.dll", EntryPoint = "pango_layout_get_context", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr ContextW(IntPtr layout);
        [DllImport("libpango-1.0.0.dylib", EntryPoint = "pango_layout_get_context", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr ContextM(IntPtr layout);
        [DllImport("libpango-1.0.so.0", EntryPoint = "pango_layout_get_context", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr ContextL(IntPtr layout);
        [DllImport("libpango-1.0-0.dll", EntryPoint = "pango_layout_context_changed", CallingConvention = CallingConvention.Cdecl)] private static extern void ChangedW(IntPtr layout);
        [DllImport("libpango-1.0.0.dylib", EntryPoint = "pango_layout_context_changed", CallingConvention = CallingConvention.Cdecl)] private static extern void ChangedM(IntPtr layout);
        [DllImport("libpango-1.0.so.0", EntryPoint = "pango_layout_context_changed", CallingConvention = CallingConvention.Cdecl)] private static extern void ChangedL(IntPtr layout);
        [DllImport("libpangocairo-1.0-0.dll", EntryPoint = "pango_cairo_context_set_font_options", CallingConvention = CallingConvention.Cdecl)] private static extern void SetOptionsW(IntPtr context, IntPtr options);
        [DllImport("libpangocairo-1.0.0.dylib", EntryPoint = "pango_cairo_context_set_font_options", CallingConvention = CallingConvention.Cdecl)] private static extern void SetOptionsM(IntPtr context, IntPtr options);
        [DllImport("libpangocairo-1.0.so.0", EntryPoint = "pango_cairo_context_set_font_options", CallingConvention = CallingConvention.Cdecl)] private static extern void SetOptionsL(IntPtr context, IntPtr options);
    }

    // One static import set per OS library name, matching the line drawing imports below.
    private static int NextHan(string text, int index, ref int offset)
    {
        while (index < text.Length && !IsHan(text, index))
        {
            var pair = char.IsSurrogatePair(text, index);
            offset += pair ? 4 : text[index] < 0x80 ? 1 : text[index] < 0x800 ? 2 : 3;
            index += pair ? 2 : 1;
        }
        return index;
    }

    private static bool IsHan(string text, int index)
    {
        if (text[index] < 0x2E80) return false;
        var scalar = char.IsSurrogatePair(text, index) ? char.ConvertToUtf32(text, index) : text[index];
        // GLib's Unicode Script property, not the entire CJK punctuation or Kana block.
        const int GUnicodeScriptHan = 17;
        return PangoAttributes.Instance.Script(scalar) == GUnicodeScriptHan;
    }

    private sealed class PangoAttributes
    {
        internal static readonly PangoAttributes Instance = new();
        private readonly int _os = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? 0 : RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? 1 : 2;
        internal int Script(int value) => _os == 0 ? ScriptW(value) : _os == 1 ? ScriptM(value) : ScriptL(value);
        internal IntPtr ChineseLanguage() => _os == 0 ? LanguageW("zh-CN") : _os == 1 ? LanguageM("zh-CN") : LanguageL("zh-CN");
        internal void InsertLanguage(IntPtr list, IntPtr language, int start, int end)
        {
            var attr = _os == 0 ? AttrW(language) : _os == 1 ? AttrM(language) : AttrL(language);
            // PangoAttribute starts with the class pointer followed by start_index and end_index.
            Marshal.WriteInt32(attr, IntPtr.Size, start);
            Marshal.WriteInt32(attr, IntPtr.Size + sizeof(int), end);
            Insert(list, attr); // takes ownership
        }
        [DllImport("libglib-2.0-0.dll", EntryPoint = "g_unichar_get_script", CallingConvention = CallingConvention.Cdecl)] private static extern int ScriptW(int value);
        [DllImport("libglib-2.0.0.dylib", EntryPoint = "g_unichar_get_script", CallingConvention = CallingConvention.Cdecl)] private static extern int ScriptM(int value);
        [DllImport("libglib-2.0.so.0", EntryPoint = "g_unichar_get_script", CallingConvention = CallingConvention.Cdecl)] private static extern int ScriptL(int value);
        [DllImport("libpango-1.0-0.dll", EntryPoint = "pango_language_from_string", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr LanguageW([MarshalAs(UnmanagedType.LPStr)] string language);
        [DllImport("libpango-1.0.0.dylib", EntryPoint = "pango_language_from_string", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr LanguageM([MarshalAs(UnmanagedType.LPStr)] string language);
        [DllImport("libpango-1.0.so.0", EntryPoint = "pango_language_from_string", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr LanguageL([MarshalAs(UnmanagedType.LPStr)] string language);
        [DllImport("libpango-1.0-0.dll", EntryPoint = "pango_attr_language_new", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr AttrW(IntPtr language);
        [DllImport("libpango-1.0.0.dylib", EntryPoint = "pango_attr_language_new", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr AttrM(IntPtr language);
        [DllImport("libpango-1.0.so.0", EntryPoint = "pango_attr_language_new", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr AttrL(IntPtr language);
        internal IntPtr ListNew() => _os == 0 ? NewW() : _os == 1 ? NewM() : NewL();
        internal void Insert(IntPtr list, IntPtr attribute) { if (_os == 0) InsertW(list, attribute); else if (_os == 1) InsertM(list, attribute); else InsertL(list, attribute); }
        internal IntPtr LetterSpacing(int units) => _os == 0 ? SpacingW(units) : _os == 1 ? SpacingM(units) : SpacingL(units);
        internal IntPtr FontFeatures(IntPtr css) => _os == 0 ? FeaturesW(css) : _os == 1 ? FeaturesM(css) : FeaturesL(css);
        internal void SetAttributes(IntPtr layout, IntPtr list) { if (_os == 0) SetW(layout, list); else if (_os == 1) SetM(layout, list); else SetL(layout, list); }
        internal void Unref(IntPtr list) { if (_os == 0) UnrefW(list); else if (_os == 1) UnrefM(list); else UnrefL(list); }
        [DllImport("libpango-1.0-0.dll", EntryPoint = "pango_attr_list_new", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr NewW();
        [DllImport("libpango-1.0.0.dylib", EntryPoint = "pango_attr_list_new", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr NewM();
        [DllImport("libpango-1.0.so.0", EntryPoint = "pango_attr_list_new", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr NewL();
        [DllImport("libpango-1.0-0.dll", EntryPoint = "pango_attr_list_insert", CallingConvention = CallingConvention.Cdecl)] private static extern void InsertW(IntPtr list, IntPtr attribute);
        [DllImport("libpango-1.0.0.dylib", EntryPoint = "pango_attr_list_insert", CallingConvention = CallingConvention.Cdecl)] private static extern void InsertM(IntPtr list, IntPtr attribute);
        [DllImport("libpango-1.0.so.0", EntryPoint = "pango_attr_list_insert", CallingConvention = CallingConvention.Cdecl)] private static extern void InsertL(IntPtr list, IntPtr attribute);
        [DllImport("libpango-1.0-0.dll", EntryPoint = "pango_attr_letter_spacing_new", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr SpacingW(int units);
        [DllImport("libpango-1.0.0.dylib", EntryPoint = "pango_attr_letter_spacing_new", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr SpacingM(int units);
        [DllImport("libpango-1.0.so.0", EntryPoint = "pango_attr_letter_spacing_new", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr SpacingL(int units);
        [DllImport("libpango-1.0-0.dll", EntryPoint = "pango_attr_font_features_new", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr FeaturesW(IntPtr css);
        [DllImport("libpango-1.0.0.dylib", EntryPoint = "pango_attr_font_features_new", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr FeaturesM(IntPtr css);
        [DllImport("libpango-1.0.so.0", EntryPoint = "pango_attr_font_features_new", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr FeaturesL(IntPtr css);
        [DllImport("libpango-1.0-0.dll", EntryPoint = "pango_layout_set_attributes", CallingConvention = CallingConvention.Cdecl)] private static extern void SetW(IntPtr layout, IntPtr list);
        [DllImport("libpango-1.0.0.dylib", EntryPoint = "pango_layout_set_attributes", CallingConvention = CallingConvention.Cdecl)] private static extern void SetM(IntPtr layout, IntPtr list);
        [DllImport("libpango-1.0.so.0", EntryPoint = "pango_layout_set_attributes", CallingConvention = CallingConvention.Cdecl)] private static extern void SetL(IntPtr layout, IntPtr list);
        [DllImport("libpango-1.0-0.dll", EntryPoint = "pango_attr_list_unref", CallingConvention = CallingConvention.Cdecl)] private static extern void UnrefW(IntPtr list);
        [DllImport("libpango-1.0.0.dylib", EntryPoint = "pango_attr_list_unref", CallingConvention = CallingConvention.Cdecl)] private static extern void UnrefM(IntPtr list);
        [DllImport("libpango-1.0.so.0", EntryPoint = "pango_attr_list_unref", CallingConvention = CallingConvention.Cdecl)] private static extern void UnrefL(IntPtr list);
    }

    [DllImport("libpango-1.0-0.dll", EntryPoint = "pango_layout_get_line_readonly", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr LineWindows(IntPtr layout, int index);
    [DllImport("libpango-1.0.so.0", EntryPoint = "pango_layout_get_line_readonly", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr LineLinux(IntPtr layout, int index);
    [DllImport("libpango-1.0.0.dylib", EntryPoint = "pango_layout_get_line_readonly", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr LineMac(IntPtr layout, int index);
    [DllImport("libpangocairo-1.0-0.dll", EntryPoint = "pango_cairo_show_layout_line", CallingConvention = CallingConvention.Cdecl)]
    private static extern void ShowWindows(IntPtr cairo, IntPtr line);
    [DllImport("libpangocairo-1.0.so.0", EntryPoint = "pango_cairo_show_layout_line", CallingConvention = CallingConvention.Cdecl)]
    private static extern void ShowLinux(IntPtr cairo, IntPtr line);
    [DllImport("libpangocairo-1.0.0.dylib", EntryPoint = "pango_cairo_show_layout_line", CallingConvention = CallingConvention.Cdecl)]
    private static extern void ShowMac(IntPtr cairo, IntPtr line);
    [DllImport("libpangocairo-1.0-0.dll",EntryPoint="pango_cairo_layout_line_path",CallingConvention=CallingConvention.Cdecl)] private static extern void PathWindows(IntPtr cairo,IntPtr line);
    [DllImport("libpangocairo-1.0.so.0",EntryPoint="pango_cairo_layout_line_path",CallingConvention=CallingConvention.Cdecl)] private static extern void PathLinux(IntPtr cairo,IntPtr line);
    [DllImport("libpangocairo-1.0.0.dylib",EntryPoint="pango_cairo_layout_line_path",CallingConvention=CallingConvention.Cdecl)] private static extern void PathMac(IntPtr cairo,IntPtr line);
}
