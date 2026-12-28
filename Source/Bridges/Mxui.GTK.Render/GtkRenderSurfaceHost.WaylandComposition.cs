using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.IndependentGpu;

namespace MicroSugar.Mxui.GTK.Rendering;

public sealed partial class GtkRenderSurfaceHost
{
    private IRenderSurfaceIndependentCompositionFeature GetWaylandIndependentComposition(nint window)
    {
        var gdkDisplay = X11WindowDisplay(window); var display = WaylandDisplay(gdkDisplay); var parent = WaylandSurface(window);
        // Raw post also releases the borrowed GDK display after host disposal. It must not be suppressed by host state.
        Action<Action> post = action => Native.MainLoop.Idle(() => { action(); return false; });
        _waylandWindow = new(gdkDisplay, display, parent, GetWaylandGeometry(), post,
            () => !_disposed && !_disposing && IsVisible && IsAvailable && TopSurface is var current && current != IntPtr.Zero ? WaylandSurface(current) : 0,
            () => Native.Abi.gtk_widget_queue_draw(_area.Handle));
        var lease = _waylandWindow;
        _x11Composition = new(this, "GTK3 Wayland subsurface EGL/GLES / dedicated GPU thread", () => new OpenGlesCompositionPresenter(lease), PaintIndependentPixels,
            action => post(() => { if (!_disposed && !_disposing) action(); }), () => StateChanged?.Invoke(this, EventArgs.Empty));
        HookCompositionWindowGeometry(); StateChanged += X11Changed; return _x11Diagnostics = _x11Composition;
    }
    // The HDR host owns final destruction after asynchronous preparation exits.
    internal WaylandCompositionWindow CreateWaylandHdrWindow()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) throw new PlatformNotSupportedException("The HDR GTK surface requires Linux Wayland.");
        if (!IsAvailable || !IsVisible || Native.Abi.gtk_widget_get_allocated_width(_area.Handle) <= 0 || Native.Abi.gtk_widget_get_allocated_height(_area.Handle) <= 0)
            throw new InvalidOperationException("Map and allocate a nonempty GTK HDR surface before creating its native window.");
        nint surface = TopSurface;
        var type = LinuxTypeFromName("GdkWaylandWindow");
        if (surface == 0 || type == 0 || X11InstanceIsA(surface, type) == 0) throw new NotSupportedException("GTK HDR requires Wayland color management; X11/GLX is SDR only.");
        if (_waylandWindow is not null || _x11Composition is not null) throw new InvalidOperationException("This GTK surface already owns an independent compositor.");
        var gdkDisplay = X11WindowDisplay(surface);
        Action<Action> post = action => Native.MainLoop.Idle(() => { action(); return false; });
        _waylandWindow = new(gdkDisplay, WaylandDisplay(gdkDisplay), WaylandSurface(surface), GetWaylandGeometry(), post,
            () => !_disposed && !_disposing && IsVisible && IsAvailable && TopSurface is var current && current != IntPtr.Zero ? WaylandSurface(current) : 0,
            () => Native.Abi.gtk_widget_queue_draw(_area.Handle), requireHdr: true);
        _waylandExternalOwner = true; HookCompositionWindowGeometry(); StateChanged += X11Changed; return _waylandWindow;
    }
    internal void ReleaseWaylandHdrWindow(WaylandCompositionWindow window)
    { if (ReferenceEquals(_waylandWindow, window)) ReleaseX11IndependentComposition(); else window.CancelOnUiThread(); }
    private WaylandCompositionWindow.Geometry GetWaylandGeometry()
    {
        var top = Native.Abi.gtk_widget_get_toplevel(_area.Handle);
        if (!Native.Gtk.Allocation.Translate(_area.Handle, top, 0, 0, out var x, out var y)) throw new NotSupportedException("No Wayland target coordinates.");
        var left = x; var up = y; var right = x + Native.Abi.gtk_widget_get_allocated_width(_area.Handle); var bottom = y + Native.Abi.gtk_widget_get_allocated_height(_area.Handle);
        for (var ancestor = Native.Abi.gtk_widget_get_parent(_area.Handle); ancestor != IntPtr.Zero; ancestor = Native.Abi.gtk_widget_get_parent(ancestor))
            if (Native.Gtk.Allocation.Translate(ancestor, top, 0, 0, out var ax, out var ay))
            { left = Math.Max(left, ax); up = Math.Max(up, ay); right = Math.Min(right, ax + Native.Abi.gtk_widget_get_allocated_width(ancestor)); bottom = Math.Min(bottom, ay + Native.Abi.gtk_widget_get_allocated_height(ancestor)); }
        return new(x, y, Native.Abi.gtk_widget_get_allocated_width(_area.Handle), Native.Abi.gtk_widget_get_allocated_height(_area.Handle), left - x, up - y, right - left, bottom - up);
    }
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_wayland_display_get_wl_display")] private static extern nint WaylandDisplay(nint display);
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_wayland_window_get_wl_surface")] private static extern nint WaylandSurface(nint window);
}
