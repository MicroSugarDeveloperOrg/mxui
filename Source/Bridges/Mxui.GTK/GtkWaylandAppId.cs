using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK;

/// <summary>Standard WaylandProperties.AppId: sets the Wayland app_id of a realized window (gdk_wayland_window_set_application_id). Windows of other
/// backends (X11, Windows, macOS) and GDK builds without Wayland are left alone.</summary>
internal static class GtkWaylandAppId
{
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_wayland_window_get_type")] private static extern nint WaylandType();
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_wayland_window_set_application_id")] private static extern void SetApplicationId(nint window, byte[] utf8Id);
    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_type_check_instance_is_a")] private static extern int IsA(nint instance, nint type);

    internal static void Apply(nint window, string? id)
    {
        if (window == 0 || string.IsNullOrEmpty(id) || !RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) return;
        try { if (IsA(window, WaylandType()) != 0) SetApplicationId(window, System.Text.Encoding.UTF8.GetBytes(id + "\0")); }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }
}
