using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.IndependentGpu;

namespace MicroSugar.Mxui.GTK.Rendering;

public sealed partial class GtkRenderSurfaceHost
{
    private GpuIndependentCompositionFeature? _x11Composition;
    private IRenderSurfaceIndependentCompositionFeature? _x11Diagnostics;
    private X11CompositionWindow? _x11Window;
    private WaylandCompositionWindow? _waylandWindow;
    private bool _waylandExternalOwner;
    private uint _x11MoveIdle;
    private readonly List<(IntPtr Source, Native.Gdk.WidgetSignal Signal)> _geometrySignals = new();
    private IntPtr TopSurface
    {
        get
        {
            var top = Native.Abi.gtk_widget_get_toplevel(_area.Handle);
            return top == IntPtr.Zero ? IntPtr.Zero : Native.Abi.gtk_widget_get_window(top);
        }
    }

    private System.ComponentModel.INotifyPropertyChanged? _observedWindow;
    private void RevokeX11Surface()
    {
        if (_x11Window != null)
            _x11Composition?.RejectBackdrop("The X11 surface is no longer unobstructed and opaque.");
    }
    private void WindowCoverageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(IWindow.Opacity) or nameof(IWindow.Shape) or
            nameof(IWindow.Backdrop) or nameof(IWindow.CornerRadius))
            if (!CanCoverX11Surface()) RevokeX11Surface();
    }
    private bool CanCoverX11Surface()
    {
        if (_nativeOverlay?.HasVisibleSlots == true) return false;
        var top = Native.Abi.gtk_widget_get_toplevel(_area.Handle);
        if (MxuiApplication.SharedApplication is { } app)
            foreach (var window in app.Windows.All)
                if (window.Handler?.PlatformView?.View is Native.Gtk.Window w && w.Handle == top)
                {
                    if (_observedWindow == null && window is System.ComponentModel.INotifyPropertyChanged observable)
                    {
                        _observedWindow = observable;
                        observable.PropertyChanged += WindowCoverageChanged;
                    }
                    return window.Opacity >= 1 && window.CornerRadius <= 0 && window.Shape == null &&
                        window.Backdrop != WindowBackdropKind.Transparent;
                }
        return true;
    }

    private IRenderSurfaceIndependentCompositionFeature? GetX11IndependentComposition()
    {
        if (_disposed || _disposing || !IsAvailable || !IsVisible || Native.Abi.gtk_widget_get_allocated_width(_area.Handle) <= 0 || Native.Abi.gtk_widget_get_allocated_height(_area.Handle) <= 0) return null;
        if (_x11Composition?.RenderError is not null)
        {
            if (!_x11Composition.CoverageLost) _independentFailedGeneration = Info.Generation;
            ReleaseX11IndependentComposition();
            return null;
        }
        if (_x11Composition is not null) return _x11Composition;
        if (_independentFailedGeneration == Info.Generation) return null;
        var window = TopSurface;
        if (window == IntPtr.Zero) return null;
        try
        {
            var waylandType = LinuxTypeFromName("GdkWaylandWindow");
            if (waylandType != 0 && X11InstanceIsA(window, waylandType) != 0) return GetWaylandIndependentComposition(window);
            if (X11InstanceIsA(window, X11WindowType()) == 0 || !CanCoverX11Surface()) return null; // Wayland is not X11.
            var display = X11WindowDisplay(window);
            var name = Native.Utf8.Read(X11DisplayName(display)) ?? throw new NotSupportedException("No GDK display name.");
            _x11Window = new(X11GetXid(window), name, GetCompositionWindowGeometry());
            var lease = _x11Window;
            _x11Composition = new(this, "GTK3 X11 EGL/GLES / dedicated presentation thread", () => new OpenGlesCompositionPresenter(lease), PaintIndependentPixels,
                action => Native.MainLoop.Idle(() => { if (!_disposed && !_disposing) action(); return false; }), () => StateChanged?.Invoke(this, EventArgs.Empty)) { RequiresBackdrop = true };
            // Capture the lease, not a mutable owner field, in the asynchronous factory.
            HookCompositionWindowGeometry(); StateChanged += X11Changed; return _x11Diagnostics = _x11Composition;
        }
        catch (Exception error) when (error is NotSupportedException or DllNotFoundException or EntryPointNotFoundException)
        { ReleaseX11IndependentComposition(); _independentFailedGeneration = Info.Generation; return null; }
    }
    private X11CompositionWindow.Geometry GetCompositionWindowGeometry()
    {
        var top = Native.Abi.gtk_widget_get_toplevel(_area.Handle); if (!Native.Gtk.Allocation.Translate(_area.Handle, top, 0, 0, out var x, out var y)) throw new NotSupportedException("No X11 target coordinates.");
        var scale = GtkViewLayout.GetGtkToDeviceScale(_area); var left = (double)x; var right = left + Native.Abi.gtk_widget_get_allocated_width(_area.Handle);
        var up = (double)y; var bottom = up + Native.Abi.gtk_widget_get_allocated_height(_area.Handle);
        for (var ancestor = Native.Abi.gtk_widget_get_parent(_area.Handle); ancestor != IntPtr.Zero; ancestor = Native.Abi.gtk_widget_get_parent(ancestor))
        {
            if (Native.Gtk.Allocation.Translate(ancestor, top, 0, 0, out var ax, out var ay))
            { left = Math.Max(left, ax); up = Math.Max(up, ay); right = Math.Min(right, ax + Native.Abi.gtk_widget_get_allocated_width(ancestor)); bottom = Math.Min(bottom, ay + Native.Abi.gtk_widget_get_allocated_height(ancestor)); }
        }
        return new(checked((int)Math.Round(x * scale)), checked((int)Math.Round(y * scale)), Info.PixelWidth, Info.PixelHeight,
            Math.Min(Info.PixelWidth, Math.Max(0, checked((int)Math.Ceiling((left - x) * scale)))), Math.Min(Info.PixelHeight, Math.Max(0, checked((int)Math.Ceiling((up - y) * scale)))),
            Math.Max(0, checked((int)Math.Floor((right - left) * scale))), Math.Max(0, checked((int)Math.Floor((bottom - up) * scale))));
    }
    private void HookCompositionWindowGeometry()
    {
        for (var ancestor = Native.Abi.gtk_widget_get_parent(_area.Handle); ancestor != IntPtr.Zero; ancestor = Native.Abi.gtk_widget_get_parent(ancestor))
        {
            var signal = new Native.Gdk.WidgetSignal(ancestor, _ => ScheduleCompositionWindowMove());
            _geometrySignals.Add((Native.Abi.g_object_ref(ancestor), signal));
            if (Native.Abi.g_type_check_instance_is_a(ancestor, Native.Abi.gtk_scrolled_window_get_type()) == 0) continue;
            WatchAdjustment(Native.Abi.gtk_scrolled_window_get_hadjustment(ancestor));
            WatchAdjustment(Native.Abi.gtk_scrolled_window_get_vadjustment(ancestor));
        }
    }

    private void WatchAdjustment(IntPtr adjustment)
    {
        if (adjustment == IntPtr.Zero) return;
        var signal = new Native.Gdk.WidgetSignal(adjustment, "value-changed", ScheduleCompositionWindowMove);
        _geometrySignals.Add((Native.Abi.g_object_ref(adjustment), signal));
    }

    private void X11Changed(object? sender, EventArgs args)
    { if (!IsVisible || !IsAvailable) ReleaseX11IndependentComposition(); else ScheduleCompositionWindowMove(); }
    private void ScheduleCompositionWindowMove()
    {
        if ((_x11Window is null && _waylandWindow is null && _independentWindow is null) || _disposed || _disposing || _x11MoveIdle != 0) return;
        _x11MoveIdle = Native.MainLoop.Idle(() =>
        {
            _x11MoveIdle = 0;
            if (IsVisible && IsAvailable) MoveIndependentWindow();
            if (IsVisible && IsAvailable && _x11Window is { } window && _x11Composition is { RenderError: null } feature && window.SetGeometry(GetCompositionWindowGeometry())) feature.InvalidatePresentation();
            if (IsVisible && IsAvailable && _waylandWindow is { } wayland && wayland.SetGeometry(GetWaylandGeometry()))
            { _x11Composition?.InvalidatePresentation(); if (_waylandExternalOwner) RequestFrame(); }
            return false;
        });
    }
    private void ReleaseX11IndependentComposition()
    {
        if (_observedWindow != null) _observedWindow.PropertyChanged -= WindowCoverageChanged;
        _observedWindow = null;
        StateChanged -= X11Changed;
        if (_x11MoveIdle != 0) Native.MainLoop.Remove(_x11MoveIdle); _x11MoveIdle = 0;
        foreach (var item in _geometrySignals)
        {
            item.Signal.Disconnect(item.Source);
            Native.Abi.g_object_unref(item.Source);
        }
        _geometrySignals.Clear();
        var feature = _x11Composition; _x11Composition = null; _x11Window = null;
        var wayland = _waylandWindow; _waylandWindow = null; wayland?.CancelOnUiThread();
        feature?.Dispose(); if (feature is null && !_waylandExternalOwner) wayland?.Dispose(); _waylandExternalOwner = false; // Worker owns an initialized native lease.
        if (_disposing || _disposed || !IsVisible || !IsAvailable) _x11Diagnostics = null;
    }
    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_type_check_instance_is_a")] private static extern int X11InstanceIsA(nint value, nuint type);
    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_type_from_name")] private static extern nuint LinuxTypeFromName(string name);
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_x11_window_get_type")] private static extern nuint X11WindowType();
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_x11_window_get_xid")] private static extern nuint X11GetXid(nint value);
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_window_get_display")] private static extern nint X11WindowDisplay(nint value);
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_display_get_name")] private static extern nint X11DisplayName(nint value);
}
