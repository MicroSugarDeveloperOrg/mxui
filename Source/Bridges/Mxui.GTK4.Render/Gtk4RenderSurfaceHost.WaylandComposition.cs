using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.IndependentGpu;

namespace MicroSugar.Mxui.GTK4.Rendering;

public sealed partial class Gtk4RenderSurfaceHost
{
    private IRenderSurfaceIndependentCompositionFeature GetWaylandIndependentComposition(nint surface)
    {
        var gdkDisplay = X11SurfaceDisplay(surface); var display = WaylandDisplay(gdkDisplay); var parent = WaylandSurface(surface);
        Action<Action> post = action => GLib.Functions.IdleAdd(200, () => { action(); return false; });
        _waylandWindow = new(gdkDisplay, display, parent, GetWaylandGeometry(), post,
            () => !_disposed && !_disposing && IsVisible && IsAvailable && _surface is { } current ? WaylandSurface(current.Handle.DangerousGetHandle()) : 0,
            () => _area.QueueDraw());
        var lease = _waylandWindow;
        _x11Composition = new(this, "GTK4 Wayland subsurface EGL/GLES / dedicated GPU thread", () => new OpenGlesCompositionPresenter(lease), PaintIndependentPixels,
            action => post(() => { if (!_disposed && !_disposing) action(); }), () => StateChanged?.Invoke(this, EventArgs.Empty));
        HookIndependentGeometry(); StateChanged += X11Changed; return _x11Diagnostics = _x11Composition;
    }
    // The HDR host owns final destruction after asynchronous preparation exits.
    internal WaylandCompositionWindow CreateWaylandHdrWindow()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) throw new PlatformNotSupportedException("The HDR GTK surface requires Linux Wayland.");
        if (!IsAvailable || !IsVisible || _area.GetWidth() <= 0 || _area.GetHeight() <= 0)
            throw new InvalidOperationException("Map and allocate a nonempty GTK HDR surface before creating its native window.");
        var surface = _surface?.Handle.DangerousGetHandle() ?? (nint)0;
        var type = LinuxTypeFromName("GdkWaylandSurface");
        if (surface == 0 || type == 0 || X11InstanceIsA(surface, type) == 0) throw new NotSupportedException("GTK HDR requires Wayland color management; X11/GLX is SDR only.");
        if (_waylandWindow is not null || _x11Composition is not null) throw new InvalidOperationException("This GTK surface already owns an independent compositor.");
        var gdkDisplay = X11SurfaceDisplay(surface);
        Action<Action> post = action => GLib.Functions.IdleAdd(200, () => { action(); return false; });
        _waylandWindow = new(gdkDisplay, WaylandDisplay(gdkDisplay), WaylandSurface(surface), GetWaylandGeometry(), post,
            () => !_disposed && !_disposing && IsVisible && IsAvailable && _surface is { } current ? WaylandSurface(current.Handle.DangerousGetHandle()) : 0,
            () => _area.QueueDraw(), requireHdr: true);
        _waylandExternalOwner = true; HookIndependentGeometry(); StateChanged += X11Changed; return _waylandWindow;
    }
    internal void ReleaseWaylandHdrWindow(WaylandCompositionWindow window)
    { if (ReferenceEquals(_waylandWindow, window)) ReleaseX11IndependentComposition(); else window.CancelOnUiThread(); }
    private WaylandCompositionWindow.Geometry GetWaylandGeometry()
    {
        var widget = _area.Handle.DangerousGetHandle(); var native = X11Native(widget); var origin = default(NativePoint);
        if (native == 0 || X11ComputePoint(widget, native, in origin, out var p) == 0) throw new NotSupportedException("No Wayland target coordinates.");
        X11SurfaceTransform(native, out var tx, out var ty);
        var left = (double)p.X; var top = (double)p.Y; var right = left + _area.GetWidth(); var bottom = top + _area.GetHeight();
        for (var ancestor = _area.GetParent(); ancestor is not null; ancestor = ancestor.GetParent())
            if (X11ComputePoint(ancestor.Handle.DangerousGetHandle(), native, in origin, out var ap) != 0)
            { left = Math.Max(left, ap.X); top = Math.Max(top, ap.Y); right = Math.Min(right, ap.X + ancestor.GetWidth()); bottom = Math.Min(bottom, ap.Y + ancestor.GetHeight()); }
        var clipX = checked((int)Math.Ceiling(left - p.X)); var clipY = checked((int)Math.Ceiling(top - p.Y));
        var clipRight = checked((int)Math.Floor(right - p.X)); var clipBottom = checked((int)Math.Floor(bottom - p.Y));
        return new(checked((int)Math.Round(p.X + tx)), checked((int)Math.Round(p.Y + ty)), _area.GetWidth(), _area.GetHeight(),
            clipX, clipY, Math.Max(0, clipRight - clipX), Math.Max(0, clipBottom - clipY));
    }
    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_wayland_display_get_wl_display")] private static extern nint WaylandDisplay(nint display);
    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_wayland_surface_get_wl_surface")] private static extern nint WaylandSurface(nint surface);
}
