using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.NativeWindows;

namespace MicroSugar.Mxui.GTK4.Rendering;

public sealed partial class Gtk4RenderSurfaceHost
{
    private WindowsIndependentCompositionFeature? _independentComposition;
    private NativeCompositionChildWindow? _independentWindow;
    private long _independentFailedGeneration = -1;
    private uint _independentMoveIdle;
    private IRenderSurfaceIndependentCompositionFeature? GetIndependentComposition()
    {
        CheckThread();
        if (OperatingSystem.IsLinux()) return GetX11IndependentComposition();
        if (_disposed || _disposing || !OperatingSystem.IsWindows() || !IsAvailable || !IsVisible || !WindowsIndependentCompositionFeature.IsAvailable) return null;
        if (_independentComposition?.IsDisposed == true) ReleaseIndependentComposition();
        if (_independentComposition is not null) return _independentComposition;
        if (_independentFailedGeneration == Info.Generation) return null;
        try
        {
            var native = GetNativeWidget(_area.Handle.DangerousGetHandle()); if (native == 0) return null;
            var surface = GetNativeSurface(native); if (surface == 0) return null;
            var hwnd = GetWin32Handle(surface); if (hwnd == 0) return null;
            _independentWindow = new(hwnd); MoveIndependentWindow();
            _independentComposition = new(this, _independentWindow.Handle, PaintIndependentPixels, action =>
                GLib.Functions.IdleAdd(200, () => { if (!_disposed && !_disposing) action(); return false; }), feature =>
                { if (ReferenceEquals(_independentComposition, feature)) ReleaseIndependentComposition(); });
            StateChanged += IndependentChanged;
            HookIndependentGeometry();
            return _independentComposition;
        }
        catch (Exception error) when (error is COMException or NotSupportedException or DllNotFoundException or EntryPointNotFoundException or System.ComponentModel.Win32Exception)
        { ReleaseIndependentComposition(); _independentFailedGeneration = Info.Generation; return null; }
    }
    private void IndependentChanged(object? sender, EventArgs args)
    { if (!IsAvailable || !IsVisible || _independentComposition?.IsDisposed == true) ReleaseIndependentComposition(); else MoveIndependentWindow(); }
    private void ScheduleIndependentMove()
    {
        if ((_independentWindow is null && _x11Window is null && _waylandWindow is null) || _disposed || _independentMoveIdle != 0) return;
        _independentMoveIdle = GLib.Functions.IdleAdd(200, () =>
        { _independentMoveIdle = 0; if (!_disposed && !_disposing && IsAvailable && IsVisible) { MoveIndependentWindow(); MoveX11Window(); } return false; });
    }
    private void MoveIndependentWindow()
    {
        if (_independentWindow is null) return;
        var widget = _area.Handle.DangerousGetHandle(); var native = GetNativeWidget(widget);
        var origin = default(NativePoint);
        if (native == 0 || ComputePoint(widget, native, in origin, out var point) == 0) return;
        // The transform is the widget origin inside the surface, which also holds the window shadow.
        GetSurfaceTransform(native, out var tx, out var ty);
        var scale = GtkViewLayout.GetGtkToDeviceScale(_area);
        _independentWindow.SetFrame(checked((int)Math.Round((point.X + tx) * scale)), checked((int)Math.Round((point.Y + ty) * scale)), Info.PixelWidth, Info.PixelHeight);
        var clip = GetIndependentClip();
        _independentWindow.SetClip(clip.ClipX, clip.ClipY, clip.ClipWidth, clip.ClipHeight);
    }
    private byte[] PaintIndependentPixels(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        using var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, info.PixelWidth, info.PixelHeight);
        using var context = new Cairo.Context(surface); context.Scale(info.ScaleX, info.ScaleY);
        using (var session = new Gtk4DrawingSession(context, info, LayoutOwner, () => { }, _effectCache, _imageCache)) painter(session.Context);
        surface.Flush(); var data = surface.GetData(); var result = new byte[checked(info.PixelWidth * info.PixelHeight * 4)];
        for (var y = 0; y < info.PixelHeight; y++) data.Slice(y * surface.Stride, info.PixelWidth * 4).CopyTo(result.AsSpan(y * info.PixelWidth * 4));
        return result;
    }
    private void ReleaseIndependentComposition()
    {
        StateChanged -= IndependentChanged;
        UnhookIndependentGeometry();
        if (_independentMoveIdle != 0) GLib.Functions.SourceRemove(_independentMoveIdle); _independentMoveIdle = 0;
        var feature = _independentComposition; _independentComposition = null;
        var window = _independentWindow; _independentWindow = null;
        DrawingSessionCleanup.Run(() => feature?.Dispose(), () => window?.Dispose(), ReleaseX11IndependentComposition);
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public float X, Y; }
    [DllImport("libgtk-4-1.dll", EntryPoint = "gtk_widget_get_native", CallingConvention = CallingConvention.Cdecl)] private static extern nint GetNativeWidget(nint widget);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gtk_native_get_surface", CallingConvention = CallingConvention.Cdecl)] private static extern nint GetNativeSurface(nint widget);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gdk_win32_surface_get_handle", CallingConvention = CallingConvention.Cdecl)] private static extern nint GetWin32Handle(nint surface);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gtk_widget_compute_point", CallingConvention = CallingConvention.Cdecl)] private static extern int ComputePoint(nint widget, nint target, in NativePoint point, out NativePoint result);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gtk_native_get_surface_transform", CallingConvention = CallingConvention.Cdecl)] private static extern void GetSurfaceTransform(nint widget, out double x, out double y);
}
