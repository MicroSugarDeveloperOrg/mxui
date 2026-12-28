using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.NativeWindows;

namespace MicroSugar.Mxui.GTK.Rendering;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

public sealed partial class GtkRenderSurfaceHost
{
    private WindowsIndependentCompositionFeature? _independentComposition;
    private NativeCompositionChildWindow? _independentWindow;
    private long _independentFailedGeneration = -1;
    private IRenderSurfaceIndependentCompositionFeature? GetIndependentComposition()
    {
        CheckThread();
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) return GetX11IndependentComposition();
        if (_disposed || _disposing || !_windowsSoftware || !IsAvailable || !IsVisible || !WindowsIndependentCompositionFeature.IsAvailable || TopSurface == IntPtr.Zero) return null;
        if (_independentComposition?.IsDisposed == true) ReleaseIndependentComposition();
        if (_independentComposition is not null) return _independentComposition;
        if (_independentFailedGeneration == Info.Generation) return null;
        try
        {
            var hwnd = GetWin32Handle(TopSurface);
            if (hwnd == 0) return null;
            _independentWindow = new(hwnd);
            MoveIndependentWindow();
            _independentComposition = new(this, _independentWindow.Handle, PaintIndependentPixels, action =>
                Native.MainLoop.Idle(() => { if (!_disposed && !_disposing) action(); return false; }), feature =>
                {
                    if (!ReferenceEquals(_independentComposition, feature)) return;
                    ReleaseIndependentComposition();
                });
            StateChanged += IndependentChanged;
            HookCompositionWindowGeometry(); // Geometry subscriptions are common to native carriers.
            return _independentComposition;
        }
        catch (Exception error) when (error is COMException or NotSupportedException or DllNotFoundException or EntryPointNotFoundException or System.ComponentModel.Win32Exception)
        { ReleaseIndependentComposition(); _independentFailedGeneration = Info.Generation; return null; }
    }
    private void IndependentChanged(object? sender, EventArgs args)
    { if (!IsAvailable || !IsVisible || _independentComposition?.IsDisposed == true) ReleaseIndependentComposition(); else ScheduleCompositionWindowMove(); }
    private void MoveIndependentWindow()
    {
        if (_independentWindow is null) return;
        var frame = GetCompositionWindowGeometry();
        _independentWindow.SetFrame(frame.X, frame.Y, frame.Width, frame.Height);
        _independentWindow.SetClip(frame.ClipX, frame.ClipY, frame.ClipWidth, frame.ClipHeight);
    }
    private byte[] PaintIndependentPixels(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        using var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, info.PixelWidth, info.PixelHeight);
        using var context = new Cairo.Context(surface); context.Scale(info.ScaleX, info.ScaleY);
        using (var session = new GtkDrawingSession(context, info, LayoutOwner, () => { }, _effectCache, _imageCache)) painter(session.Context);
        surface.Flush(); return surface.Data;
    }
    [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_win32_window_get_handle", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint GetWin32Handle(nint window);
    private void ReleaseIndependentComposition()
    {
        StateChanged -= IndependentChanged;
        var feature = _independentComposition; _independentComposition = null;
        var window = _independentWindow; _independentWindow = null;
        DrawingSessionCleanup.Run(() => feature?.Dispose(), () => window?.Dispose(), ReleaseX11IndependentComposition);
    }
}
