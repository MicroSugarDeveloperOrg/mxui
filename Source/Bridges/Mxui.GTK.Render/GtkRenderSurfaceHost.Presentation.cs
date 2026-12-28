using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK.Rendering;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

public sealed partial class GtkRenderSurfaceHost
{
    private uint _presentationIdle;
    private RenderPerformanceDiagnostics.Scope? _presentationWait;
    private string? _lastNativeTarget;
    internal int NativeSubmissionCount { get; private set; }
    internal bool HasPendingNativePresentation => _presentationIdle != 0;
    internal event EventHandler? NativeSubmissionFlushed;

    private void TraceNativeTarget(Cairo.Context context)
    {
        if (!_windowsSoftware || RenderPerformanceDiagnostics.Sink is null) return;
        var clip = context.ClipExtents();
        var window = Native.Abi.gtk_widget_get_window(_area.Handle);
        bool? native = window == IntPtr.Zero ? null : Native.Abi.gdk_window_has_native(window) != 0;
        var description = $"generation={_generation}; ownWindow={Native.Abi.gtk_widget_get_has_window(_area.Handle) != 0}; native={native}; GTK={Native.Abi.gtk_widget_get_allocated_width(_area.Handle)}x{Native.Abi.gtk_widget_get_allocated_height(_area.Handle)}; " +
            $"DIP={Info.LogicalSize.Width:F1}x{Info.LogicalSize.Height:F1}; scale={Info.ScaleX:F2},{Info.ScaleY:F2}; " +
            $"clip={clip.X:F1},{clip.Y:F1},{clip.Width:F1},{clip.Height:F1}";
        if (description == _lastNativeTarget) return;
        _lastNativeTarget = description;
        using var timing = RenderPerformanceDiagnostics.Begin("Gtk.Software.NativeTarget", description);
    }

    private void QueueNativePresentation()
    {
        if (!_windowsSoftware || _disposed || !IsAvailable || !IsVisible || _presentationIdle != 0) return;
        // GTK copies its paint buffer after our draw callback returns. Flush the
        // thread's GDI batch from a one-shot idle, after that copy, not inline
        // inside Draw and not by pumping messages or disabling GDI batching.
        var generation = _generation;
        _presentationWait = RenderPerformanceDiagnostics.Begin("Gtk.Software.WaitForPresent", nameof(GtkRenderSurfaceHost));
        DrawingFrameScheduling.Register(() =>
        {
            _presentationIdle = Native.MainLoop.HighIdle(() =>
            {
                _presentationIdle = 0;
                if (_disposed || !IsAvailable || !IsVisible || generation != _generation)
                { _presentationWait = null; return false; }
                _presentationWait?.Dispose(); _presentationWait = null;
                bool success;
                using (RenderPerformanceDiagnostics.Begin("Gtk.Software.PresentFlush", nameof(GtkRenderSurfaceHost)))
                {
                    Native.Abi.gdk_display_flush(Native.Abi.gtk_widget_get_display(_area.Handle));
                    success = GdiFlush();
                }
                NativeSubmissionCount++;
                if (!success)
                {
                    using var failure = RenderPerformanceDiagnostics.Begin("Gtk.Software.PresentFailure", "GdiFlush returned false");
                }
                else NativeSubmissionFlushed?.Invoke(this, EventArgs.Empty);
                return false;
            }); // After the current paint returns, before another repaint can starve this submission.
            if (_presentationIdle == 0) throw new InvalidOperationException("GTK presentation idle registration failed.");
        }, CancelNativePresentation);
    }
    private void CancelNativePresentation()
    {
        var source = _presentationIdle; _presentationIdle = 0; _presentationWait = null;
        if (source != 0) Native.MainLoop.Remove(source);
    }
    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GdiFlush();
}
