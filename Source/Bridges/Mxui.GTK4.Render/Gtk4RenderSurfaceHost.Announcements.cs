using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK4.Rendering;

public sealed partial class Gtk4RenderSurfaceHost
{
    private bool _announcementUnavailable;
    internal void Announce(string text)
    {
        if (_disposed || _announcementUnavailable) return;
        try
        {
            var widget = _area.Handle.DangerousGetHandle();
            if (!CanAnnounceWidget(widget)) return;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) AnnounceWindows(widget, text, 1);
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) AnnounceMac(widget, text, 1);
            else AnnounceLinux(widget, text, 1);
        }
        catch (EntryPointNotFoundException) { _announcementUnavailable = true; } // GTK < 4.14.
        catch (DllNotFoundException) { _announcementUnavailable = true; }
    }

    // Export availability alone is insufficient: GTK's test AT context has no
    // announcement implementation. GTK 4.24 calls that null virtual function
    // once the context is realized, including on Windows builds without an AT
    // backend. Query public GTK/GObject APIs, never private vtable offsets.
    internal static bool CanAnnounceContext(string? typeName)
        => typeName is not null and not "GtkTestATContext";
    internal static bool CanAnnounceWidget(nint widget)
    {
        if (widget == 0) return false;
        var context = Gtk.Internal.Accessible.GetAtContext(widget);
        if (context == 0) return false;
        try
        {
            var typeName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ContextTypeWindows(context)
                : RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? ContextTypeMac(context) : ContextTypeLinux(context);
            return CanAnnounceContext(Marshal.PtrToStringUTF8(typeName));
        }
        finally { GObject.Internal.Object.Unref(context); } // GetAtContext returns a full reference.
    }
    [DllImport("libgobject-2.0-0.dll", EntryPoint = "g_type_name_from_instance", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint ContextTypeWindows(nint context);
    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_type_name_from_instance", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint ContextTypeLinux(nint context);
    [DllImport("libgobject-2.0.0.dylib", EntryPoint = "g_type_name_from_instance", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint ContextTypeMac(nint context);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gtk_accessible_announce", CallingConvention = CallingConvention.Cdecl)]
    private static extern void AnnounceWindows(nint widget, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, int priority);
    [DllImport("libgtk-4.so.1", EntryPoint = "gtk_accessible_announce", CallingConvention = CallingConvention.Cdecl)]
    private static extern void AnnounceLinux(nint widget, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, int priority);
    [DllImport("libgtk-4.1.dylib", EntryPoint = "gtk_accessible_announce", CallingConvention = CallingConvention.Cdecl)]
    private static extern void AnnounceMac(nint widget, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, int priority);
}
