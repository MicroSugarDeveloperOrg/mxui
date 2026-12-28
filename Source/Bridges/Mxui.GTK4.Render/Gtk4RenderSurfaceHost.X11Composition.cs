using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.IndependentGpu;

namespace MicroSugar.Mxui.GTK4.Rendering;

public sealed partial class Gtk4RenderSurfaceHost
{
    private GpuIndependentCompositionFeature? _x11Composition;
    private IRenderSurfaceIndependentCompositionFeature? _x11Diagnostics;
    private X11CompositionWindow? _x11Window;
    private WaylandCompositionWindow? _waylandWindow;
    private bool _waylandExternalOwner;
    private readonly List<Gtk.Adjustment> _independentAdjustments = new();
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
        var top = _realizedWindow;
        if (MxuiApplication.SharedApplication is { } app)
            foreach (var window in app.Windows.All)
                if (ReferenceEquals(window.Handler?.PlatformView?.View, top))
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
        if (_disposed || _disposing || !IsVisible || !IsAvailable || _area.GetWidth() <= 0 || _area.GetHeight() <= 0) return null;
        if (_x11Composition?.RenderError is not null)
        {
            if (!_x11Composition.CoverageLost) _independentFailedGeneration = Info.Generation;
            ReleaseX11IndependentComposition();
            return null;
        }
        if (_x11Composition is not null) return _x11Composition;
        if (_independentFailedGeneration == Info.Generation || _surface is null) return null;
        try
        {
            var surface = _surface.Handle.DangerousGetHandle();
            var waylandType = LinuxTypeFromName("GdkWaylandSurface");
            if (waylandType != 0 && X11InstanceIsA(surface, waylandType) != 0) return GetWaylandIndependentComposition(surface);
            if (X11InstanceIsA(surface, X11SurfaceType()) == 0 || !CanCoverX11Surface()) return null;
            var name = Marshal.PtrToStringAnsi(X11DisplayName(X11SurfaceDisplay(surface))) ?? throw new NotSupportedException("No GDK display name.");
            _x11Window = new(X11GetXid(surface), name, GetIndependentClip()); var lease = _x11Window;
            _x11Composition = new(this, "GTK4 X11 EGL/GLES / dedicated presentation thread", () => new OpenGlesCompositionPresenter(lease), PaintIndependentPixels,
                action => GLib.Functions.IdleAdd(200, () => { if (!_disposed && !_disposing) action(); return false; }), () => StateChanged?.Invoke(this, EventArgs.Empty)) { RequiresBackdrop = true };
            HookIndependentGeometry(); StateChanged += X11Changed; return _x11Diagnostics = _x11Composition;
        }
        catch (Exception error) when (error is NotSupportedException or DllNotFoundException or EntryPointNotFoundException)
        { ReleaseX11IndependentComposition(); _independentFailedGeneration = Info.Generation; return null; }
    }
    private X11CompositionWindow.Geometry GetIndependentClip()
    {
        var widget = _area.Handle.DangerousGetHandle(); var linux = OperatingSystem.IsLinux();
        var native = linux ? X11Native(widget) : GetNativeWidget(widget); var origin = default(NativePoint);
        var ok = linux ? X11ComputePoint(widget, native, in origin, out var point) : ComputePoint(widget, native, in origin, out point);
        if (native == 0 || ok == 0) throw new NotSupportedException("No native target coordinates.");
        double tx, ty; if (linux) X11SurfaceTransform(native, out tx, out ty); else GetSurfaceTransform(native, out tx, out ty);
        var left = (double)point.X; var top = (double)point.Y; var right = left + _area.GetWidth(); var bottom = top + _area.GetHeight();
        for (var ancestor = _area.GetParent(); ancestor is not null; ancestor = ancestor.GetParent())
        {
            var h = ancestor.Handle.DangerousGetHandle();
            if ((linux ? X11ComputePoint(h, native, in origin, out var p) : ComputePoint(h, native, in origin, out p)) == 0) continue;
            left = Math.Max(left, p.X); top = Math.Max(top, p.Y); right = Math.Min(right, p.X + ancestor.GetWidth()); bottom = Math.Min(bottom, p.Y + ancestor.GetHeight());
        }
        var scale = GtkViewLayout.GetGtkToDeviceScale(_area);
        return new(checked((int)Math.Round((point.X + tx) * scale)), checked((int)Math.Round((point.Y + ty) * scale)), Info.PixelWidth, Info.PixelHeight,
            Math.Min(Info.PixelWidth, Math.Max(0, checked((int)Math.Ceiling((left - point.X) * scale)))), Math.Min(Info.PixelHeight, Math.Max(0, checked((int)Math.Ceiling((top - point.Y) * scale)))),
            Math.Max(0, checked((int)Math.Floor((right - left) * scale))), Math.Max(0, checked((int)Math.Floor((bottom - top) * scale))));
    }
    private void HookIndependentGeometry()
    {
        for (var ancestor = _area.GetParent(); ancestor is not null; ancestor = ancestor.GetParent())
        {
            if (ancestor is not Gtk.ScrolledWindow scroller) continue;
            foreach (var adjustment in new[] { scroller.GetHadjustment(), scroller.GetVadjustment() })
            { _independentAdjustments.Add(adjustment); adjustment.OnValueChanged += IndependentAdjustmentChanged; }
        }
    }
    private void UnhookIndependentGeometry()
    { foreach (var adjustment in _independentAdjustments) adjustment.OnValueChanged -= IndependentAdjustmentChanged; _independentAdjustments.Clear(); }
    private void IndependentAdjustmentChanged(Gtk.Adjustment sender, EventArgs args) => ScheduleIndependentMove();
    private void X11Changed(object? sender, EventArgs args)
    { if (!IsVisible || !IsAvailable) ReleaseX11IndependentComposition(); else ScheduleIndependentMove(); }
    private void MoveX11Window()
    {
        if (_x11Window is { } window && _x11Composition is { RenderError: null } feature && window.SetGeometry(GetIndependentClip())) feature.InvalidatePresentation();
        if (_waylandWindow is { } wayland && wayland.SetGeometry(GetWaylandGeometry()))
        { _x11Composition?.InvalidatePresentation(); if (_waylandExternalOwner) RequestFrame(); }
    }
    private void ReleaseX11IndependentComposition()
    {
        if (_observedWindow != null) _observedWindow.PropertyChanged -= WindowCoverageChanged;
        _observedWindow = null;
        StateChanged -= X11Changed; UnhookIndependentGeometry(); var feature = _x11Composition; _x11Composition = null; _x11Window = null;
        var wayland = _waylandWindow; _waylandWindow = null; wayland?.CancelOnUiThread(); feature?.Dispose(); if (feature is null && !_waylandExternalOwner) wayland?.Dispose(); _waylandExternalOwner = false;
        if (_disposing || _disposed || !IsVisible || !IsAvailable) _x11Diagnostics = null;
    }
    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_type_check_instance_is_a")] private static extern int X11InstanceIsA(nint value, nuint type);
    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_type_from_name")] private static extern nuint LinuxTypeFromName(string name);
    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_x11_surface_get_type")] private static extern nuint X11SurfaceType();
    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_x11_surface_get_xid")] private static extern nuint X11GetXid(nint value);
    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_surface_get_display")] private static extern nint X11SurfaceDisplay(nint value);
    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_display_get_name")] private static extern nint X11DisplayName(nint value);
    [DllImport("libgtk-4.so.1", EntryPoint = "gtk_widget_get_native")] private static extern nint X11Native(nint widget);
    [DllImport("libgtk-4.so.1", EntryPoint = "gtk_widget_compute_point")] private static extern int X11ComputePoint(nint widget, nint target, in NativePoint point, out NativePoint result);
    [DllImport("libgtk-4.so.1", EntryPoint = "gtk_native_get_surface_transform")] private static extern void X11SurfaceTransform(nint widget, out double x, out double y);
}
