global using static MicroSugar.Mxui.ContractTests.GtkInterop.NativeInspection;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
namespace MicroSugar.Mxui.ContractTests.GtkInterop;

// The tests inspect GTK independently of the managed bridges under test.
internal static partial class NativeInspection
{
    static NativeInspection()
    {
        NativeLibrary.SetDllImportResolver(typeof(NativeInspection).Assembly, (lib, assembly, path) =>
        {
            if (!lib.StartsWith("test-", StringComparison.Ordinal)) return 0;
            var stem = lib.Substring(5);
            var file = OperatingSystem.IsWindows() ? "lib" + stem + "-0.dll"
                : OperatingSystem.IsMacOS() ? "lib" + stem + ".0.dylib" : "lib" + stem + ".so.0";
            return NativeLibrary.Load(file, assembly, path);
        });
    }
    [LibraryImport("test-gtk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void gtk_widget_get_clip(nint p0, nint p1);
    [LibraryImport("test-gtk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial uint gtk_widget_get_state_flags(nint p0);
    [LibraryImport("test-gtk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void gtk_widget_draw(nint p0, nint p1);
    [LibraryImport("test-gtk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint gtk_window_get_focus(nint p0);
    [LibraryImport("test-gtk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int gtk_window_get_accept_focus(nint p0);
    [LibraryImport("test-gtk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void gtk_scrolled_window_get_policy(nint p0, nint p1, nint p2);
    [LibraryImport("test-gtk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial double gtk_adjustment_get_upper(nint p0);
    [LibraryImport("test-gtk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial double gtk_adjustment_get_page_size(nint p0);
    [LibraryImport("test-gtk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int gtk_popover_get_modal(nint p0);
    [LibraryImport("test-gtk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void gtk_style_context_get_background_color(nint p0, uint p1, nint p2);
    [LibraryImport("test-gtk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void gtk_style_context_get_border(nint p0, uint p1, nint p2);
    [LibraryImport("test-gtk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint gtk_style_context_list_classes(nint p0);
    [LibraryImport("test-gtk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void gtk_main_do_event(nint p0);
    [LibraryImport("test-gdk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int gdk_window_is_viewable(nint p0);
    [LibraryImport("test-gdk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint gdk_window_get_cursor(nint p0);
    [LibraryImport("test-gdk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void gdk_window_get_user_data(nint p0, nint p1);
    [LibraryImport("test-gdk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint gdk_window_get_children(nint p0);
    [LibraryImport("test-gdk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint gdk_display_get_name(nint p0);
    [LibraryImport("test-gdk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint gdk_display_get_default_seat(nint p0);
    [LibraryImport("test-gdk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint gdk_seat_get_pointer(nint p0);
    [LibraryImport("test-gdk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint gdk_seat_get_keyboard(nint p0);
    [LibraryImport("test-gdk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void gdk_event_set_device(nint p0, nint p1);
    [LibraryImport("test-gdk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint gdk_event_new(int p0);
    [LibraryImport("test-gdk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint gdk_event_copy(nint p0);
    [LibraryImport("test-gdk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void gdk_event_free(nint p0);
    [LibraryImport("test-gobject-2.0", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void g_signal_emit_by_name(nint p0, string p1, string p2);
    [LibraryImport("test-glib-2.0", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial uint g_log_set_handler(string p0, uint p1, nint p2, nint p3);
    [LibraryImport("test-glib-2.0", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void g_log_remove_handler(string p0, uint p1);
    [LibraryImport("test-atk-1.0", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int atk_object_get_role(nint p0);
    [LibraryImport("test-atk-1.0", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint atk_object_get_name(nint p0);
    [LibraryImport("test-atk-1.0", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint atk_object_ref_accessible_child(nint p0, int p1);
    [LibraryImport("test-atk-1.0", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint atk_object_ref_state_set(nint p0);
    [LibraryImport("test-atk-1.0", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int atk_state_set_contains_state(nint p0, int p1);
    [LibraryImport("test-atk-1.0", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int atk_selection_get_selection_count(nint p0);
    [LibraryImport("test-atk-1.0", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint atk_selection_ref_selection(nint p0, int p1);
    [LibraryImport("test-atk-1.0", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void atk_editable_text_set_text_contents(nint p0, string p1);
    [LibraryImport("test-atk-1.0", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint atk_text_get_text(nint p0, int p1, int p2);
    [LibraryImport("test-atk-1.0", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint atk_text_get_string_at_offset(nint p0, int p1, int p2, nint p3, nint p4);
    [LibraryImport("test-gtk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial nint gtk_accessible_get_widget(nint p0);
    [LibraryImport("test-gtk-3", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int gtk_widget_event(nint p0, nint p1);
    [LibraryImport("test-gdk_pixbuf-2.0", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int gdk_pixbuf_savev(nint p0, string p1, string p2, nint p3, nint p4, nint p5);
}
