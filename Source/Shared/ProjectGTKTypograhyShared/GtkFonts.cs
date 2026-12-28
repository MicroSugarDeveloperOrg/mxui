using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using MicroSugar.Mxui.Typography;

#if NET10_0_OR_GREATER
namespace MicroSugar.Mxui.GTK4;
#else
namespace MicroSugar.Mxui.GTK;
#endif

/// <summary>Pango consumes ordered family lists; Fontconfig assets are process-local, never installed.</summary>
public static class GtkFonts
{
    private static readonly ConditionalWeakTable<FontAsset, Registration> registered = new();
    public static string? CssFamilyList(FontDescriptor style) => FamilyList(style) is { } list
        ? string.Join(",", list.Split(',').Select(name => "\"" + name.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "") + "\"")) : null;
    public static string? FamilyList(FontDescriptor style)
    {
        var names = new List<string>();
        foreach (var candidate in FontFamilyResolver.CandidatesWithFallbacks(style)) // application fallbacks follow (standard FontFallbacks)
        {
            var name = candidate.Asset is { } asset
                ? registered.GetValue(asset, static value => new Registration(value)).Loaded ? asset.FamilyName : null
                : candidate.Source.Identifier;
            // Commas are Pango family-list delimiters, not an escape convention.
            if (name is not null && !name.Contains(',')) names.Add(name);
        }
        return names.Count == 0 ? null : string.Join(",", names);
    }
    private sealed class Registration
    {
        private readonly FontAssetFile? file;
        internal bool Loaded { get; }
        internal Registration(FontAsset asset)
        {
            try
            {
                file = FontAssetFile.For(asset);
                var filename = Encoding.UTF8.GetBytes(file.Path + "\0");
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    var map = MapWindows();
                    if (map == IntPtr.Zero) return;
                    if (IsFcWindows(map, FcTypeWindows()) == 0) return;
                    var loaded = AddWindows(IntPtr.Zero, filename) != 0;
                    if (loaded) ChangedWindows(map);
                    Loaded = loaded;
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                {
                    var map = MapUnix();
                    if (map == IntPtr.Zero) return;
                    if (IsFcUnix(map, FcTypeUnix()) == 0) return;
                    var loaded = AddUnix(IntPtr.Zero, filename) != 0;
                    if (loaded) ChangedUnix(map);
                    Loaded = loaded;
                }
            }
            catch (DllNotFoundException) { }
            catch (BadImageFormatException) { }
            catch (EntryPointNotFoundException) { }
            catch (System.IO.IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
    [DllImport("libfontconfig.so.1", EntryPoint = "FcConfigAppFontAddFile", CallingConvention = CallingConvention.Cdecl)]
    private static extern int AddUnix(IntPtr config, byte[] filename);
    [DllImport("libfontconfig-1.dll", EntryPoint = "FcConfigAppFontAddFile", CallingConvention = CallingConvention.Cdecl)]
    private static extern int AddWindows(IntPtr config, byte[] filename);
    [DllImport("libpangocairo-1.0.so.0", EntryPoint = "pango_cairo_font_map_get_default", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr MapUnix();
    [DllImport("libpangocairo-1.0-0.dll", EntryPoint = "pango_cairo_font_map_get_default", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr MapWindows();
    [DllImport("libpangoft2-1.0.so.0", EntryPoint = "pango_fc_font_map_get_type", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr FcTypeUnix();
    [DllImport("libpangoft2-1.0-0.dll", EntryPoint = "pango_fc_font_map_get_type", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr FcTypeWindows();
    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_type_check_instance_is_a", CallingConvention = CallingConvention.Cdecl)] private static extern int IsFcUnix(IntPtr map, IntPtr type);
    [DllImport("libgobject-2.0-0.dll", EntryPoint = "g_type_check_instance_is_a", CallingConvention = CallingConvention.Cdecl)] private static extern int IsFcWindows(IntPtr map, IntPtr type);
    [DllImport("libpangoft2-1.0.so.0", EntryPoint = "pango_fc_font_map_config_changed", CallingConvention = CallingConvention.Cdecl)] private static extern void ChangedUnix(IntPtr map);
    [DllImport("libpangoft2-1.0-0.dll", EntryPoint = "pango_fc_font_map_config_changed", CallingConvention = CallingConvention.Cdecl)] private static extern void ChangedWindows(IntPtr map);
}
