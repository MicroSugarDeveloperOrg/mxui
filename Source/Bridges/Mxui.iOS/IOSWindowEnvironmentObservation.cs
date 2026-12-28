using CoreGraphics;
using Foundation;
using UIKit;

namespace MicroSugar.Mxui.iOS;

internal sealed class IOSWindowEnvironmentObservation : IDisposable
{
    UIWindow? _window;
    Action? _invalidated;
    NSObject? _frame, _hide;
    CGRect? _keyboardFrame;
    bool _hidden, _disposed;
    internal IOSWindowEnvironmentObservation(UIWindow window, Action invalidated)
    {
        _window = window; _invalidated = invalidated;
        try
        {
            _frame = UIKeyboard.Notifications.ObserveDidChangeFrame((_, args) =>
            {
                if (_disposed || _window is not { IsKeyWindow: true }) return;
                _hidden = false; _keyboardFrame = args.FrameEnd; Notify();
            });
            _hide = UIKeyboard.Notifications.ObserveDidHide((_, _) =>
            {
                if (_disposed || _keyboardFrame is null) return;
                _hidden = true; _keyboardFrame = CGRect.Empty; Notify();
            });
        }
        catch { Dispose(); throw; }
    }
    void Notify()
    { try { _invalidated?.Invoke(); } catch (Exception error) { try { System.Diagnostics.Trace.TraceError(error.ToString()); } catch { } } }
    static Rect RectOf(CGRect r) => new((double)r.X, (double)r.Y, (double)r.Width, (double)r.Height);
    internal static WindowEnvironmentSnapshot Read(UIWindow window, IOSWindowEnvironmentObservation? observation = null)
    {
        var bounds = RectOf(window.Bounds);
        var root = window.RootViewController?.View;
        var host = root?.Subviews.OfType<SafeAreaContentHost>().FirstOrDefault();
        Rect? content = host is null ? null : RectOf(host.ConvertRectToView(host.Bounds, window));
        var i = window.SafeAreaInsets;
        Rect? pane = null; bool? visible = null;
        if (observation is { _disposed: false, _keyboardFrame: { } frame })
        {
            // UIKit reports the keyboard in screen coordinates, never content-local coordinates.
            pane = observation._hidden ? Rect.Zero : WindowEnvironmentSnapshot.Intersect(bounds,
                RectOf(window.ConvertRectFromCoordinateSpace(frame, window.Screen.CoordinateSpace)));
            visible = !pane.Value.IsEmpty;
        }
        var snapshot = new WindowEnvironmentSnapshot(bounds, content,
            new Thickness((double)i.Left, (double)i.Top, (double)i.Right, (double)i.Bottom), bounds, pane, visible);
        return host?.WindowLayoutFeatures is { } features ? snapshot.WithLayoutFeatures(features) : snapshot;
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _invalidated = null; _window = null;
        var frame = _frame; var hide = _hide; _frame = _hide = null; _keyboardFrame = null;
        try { frame?.Dispose(); } finally { hide?.Dispose(); }
    }
}
