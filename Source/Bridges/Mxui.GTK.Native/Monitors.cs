using System;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native;

// The display owns its monitors. These views are local to a synchronous query,
// never cached across a monitor-added/removed notification.
internal sealed class GdkDisplay
{
    private readonly IntPtr handle;

    private GdkDisplay(IntPtr handle) => this.handle = handle;

    internal static GdkDisplay? Default
    {
        get
        {
            var p = Abi.gdk_display_get_default();
            return p == IntPtr.Zero ? null : new GdkDisplay(p);
        }
    }

    internal int NMonitors => Abi.gdk_display_get_n_monitors(handle);
    internal GdkMonitor? PrimaryMonitor => GdkMonitor.Wrap(Abi.gdk_display_get_primary_monitor(handle));
    internal GdkMonitor? GetMonitor(int index) => GdkMonitor.Wrap(Abi.gdk_display_get_monitor(handle, index));
    internal GdkMonitor? GetMonitorAtWindow(IntPtr window) =>
        GdkMonitor.Wrap(Abi.gdk_display_get_monitor_at_window(handle, window));
}

internal sealed unsafe class GdkMonitor
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rectangle
    {
        internal int X, Y, Width, Height;
    }

    private readonly IntPtr handle;
    private GdkMonitor(IntPtr handle) => this.handle = handle;
    internal static GdkMonitor? Wrap(IntPtr handle) => handle == IntPtr.Zero ? null : new GdkMonitor(handle);

    internal Rectangle Geometry
    {
        get
        {
            Rectangle rect = default;
            Abi.gdk_monitor_get_geometry(handle, (IntPtr)(&rect));
            return rect;
        }
    }

    internal Rectangle Workarea
    {
        get
        {
            Rectangle rect = default;
            Abi.gdk_monitor_get_workarea(handle, (IntPtr)(&rect));
            return rect;
        }
    }

    internal int ScaleFactor => Abi.gdk_monitor_get_scale_factor(handle);
    internal int RefreshRate => Abi.gdk_monitor_get_refresh_rate(handle);
    internal bool IsPrimary => Abi.gdk_monitor_is_primary(handle) != 0;
    internal string? Model => Utf8.Read(Abi.gdk_monitor_get_model(handle));
    internal string? Manufacturer => Utf8.Read(Abi.gdk_monitor_get_manufacturer(handle));
}

internal sealed class MonitorWatch : IDisposable
{
    private IntPtr display, screen;
    private UIntPtr added, removed, monitors, size;

    internal MonitorWatch(Action onAdded, Action onRemoved, Action onChanged)
    {
        GtkThread.Check();
        var d = Abi.gdk_display_get_default();
        var s = Abi.gdk_screen_get_default();
        if (d == IntPtr.Zero && s == IntPtr.Zero) throw new InvalidOperationException("No GDK display.");
        try
        {
            if (d != IntPtr.Zero)
            {
                display = Abi.g_object_ref(d);
                added = Callbacks.ConnectWithArgument(display, "monitor-added", Observe(onAdded));
                removed = Callbacks.ConnectWithArgument(display, "monitor-removed", Observe(onRemoved));
            }
            if (s != IntPtr.Zero)
            {
                screen = Abi.g_object_ref(s);
                monitors = Callbacks.ConnectSimple(screen, "monitors-changed", Observe(onChanged));
                size = Callbacks.ConnectSimple(screen, "size-changed", Observe(onChanged));
            }
        }
        catch { Dispose(); throw; }
    }

    private static Callbacks.Operation Observe(Action action) =>
        new((_, _) => action(), ex => System.Diagnostics.Trace.TraceError(ex.ToString()));

    private static void Detach(ref IntPtr source, UIntPtr first, UIntPtr second)
    {
        if (source == IntPtr.Zero) return;
        if (first != UIntPtr.Zero) Abi.g_signal_handler_disconnect(source, first);
        if (second != UIntPtr.Zero) Abi.g_signal_handler_disconnect(source, second);
        Abi.g_object_unref(source);
        source = IntPtr.Zero;
    }

    public void Dispose()
    {
        GtkThread.Check();
        Detach(ref display, added, removed);
        Detach(ref screen, monitors, size);
    }
}
