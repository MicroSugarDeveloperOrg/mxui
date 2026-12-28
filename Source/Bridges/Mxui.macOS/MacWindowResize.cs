using CoreGraphics;

namespace MicroSugar.Mxui.macOS;

/// <summary>AppKit has no public edge-specific equivalent of GDK begin_resize.
/// Own a UI-thread drag monitor, preserving native frame constraints and cancellation.</summary>
internal sealed class MacWindowResize : IDisposable
{
    private readonly NSWindow _window;
    private readonly WindowChromeRole _edge;
    private readonly CGRect _initial;
    private readonly CGPoint _anchor;
    private NSObject? _monitor, _closing, _deactivated;
    internal MacWindowResize(NSWindow window, WindowChromeRole edge)
    {
        _window = window; _edge = edge; _initial = window.Frame; _anchor = NSEvent.CurrentMouseLocation;
        try
        {
            _closing = NSNotificationCenter.DefaultCenter.AddObserver(NSWindow.WillCloseNotification, _ => Dispose(), window);
            _deactivated = NSNotificationCenter.DefaultCenter.AddObserver(NSWindow.DidResignKeyNotification, _ => Dispose(), window);
            _monitor = NSEvent.AddLocalMonitorForEventsMatchingMask(NSEventMask.LeftMouseDragged | NSEventMask.LeftMouseUp | NSEventMask.KeyDown, e =>
            {
                // AppKit explicitly uses nil to consume an event; the binding's return annotation is non-null.
                if (e.Type == NSEventType.LeftMouseUp) { Dispose(); return null!; }
                if (e.Type == NSEventType.KeyDown) { if (e.KeyCode == 53) { window.SetFrame(_initial, true); Dispose(); return null!; } return e; }
                Resize(); return null!;
            });
        }
        catch { Dispose(); throw; }
    }
    private void Resize()
    {
        var point = NSEvent.CurrentMouseLocation;
        var dx = (double)(point.X - _anchor.X); var dy = (double)(point.Y - _anchor.Y);
        var left = _edge is WindowChromeRole.Left or WindowChromeRole.TopLeft or WindowChromeRole.BottomLeft;
        var right = _edge is WindowChromeRole.Right or WindowChromeRole.TopRight or WindowChromeRole.BottomRight;
        var top = _edge is WindowChromeRole.Top or WindowChromeRole.TopLeft or WindowChromeRole.TopRight;
        var bottom = _edge is WindowChromeRole.Bottom or WindowChromeRole.BottomLeft or WindowChromeRole.BottomRight;
        var width = Math.Clamp((double)_initial.Width + (left ? -dx : right ? dx : 0), Math.Max(1, (double)_window.MinSize.Width), Math.Max(1, (double)_window.MaxSize.Width));
        var height = Math.Clamp((double)_initial.Height + (bottom ? -dy : top ? dy : 0), Math.Max(1, (double)_window.MinSize.Height), Math.Max(1, (double)_window.MaxSize.Height));
        _window.SetFrame(new CGRect(left ? (double)_initial.Right - width : (double)_initial.X,
            bottom ? (double)_initial.Y + (double)_initial.Height - height : (double)_initial.Y, width, height), true);
    }
    public void Dispose()
    {
        if (_monitor is { } monitor) { _monitor = null; NSEvent.RemoveMonitor(monitor); monitor.Dispose(); }
        if (_closing is { } closing) { _closing = null; NSNotificationCenter.DefaultCenter.RemoveObserver(closing); closing.Dispose(); }
        if (_deactivated is { } deactivated) { _deactivated = null; NSNotificationCenter.DefaultCenter.RemoveObserver(deactivated); deactivated.Dispose(); }
    }
}
