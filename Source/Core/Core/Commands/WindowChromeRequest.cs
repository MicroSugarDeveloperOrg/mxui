using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

public enum WindowChromeRole { Auto, Client, Drag, Left, Top, Right, Bottom, TopLeft, TopRight, BottomLeft, BottomRight }
public enum WindowChromeAction { Settings, Resize, SystemMenu, DoubleClick }

/// <summary>Synchronous native chrome operation. Pointer.NativeEvent is borrowed only during dispatch.</summary>
public sealed class WindowChromeRequest(WindowChromeAction action, WindowChromeRole role, PointerEventArgs pointer) : RetrievePlatformValueRequest<bool>
{
    public const string Command = "WindowChrome";
    public WindowChromeAction Action { get; } = action;
    public WindowChromeRole Role { get; } = role;
    public PointerEventArgs Pointer { get; } = pointer;
    internal double DragDistance { get; set; } = 4;
    public double DoubleClickMilliseconds { get; set; } = 500;
    public double DoubleClickDistance { get; set; } = 4;
}

public static class WindowChrome
{
    private sealed class Click { internal object? Source; internal long Time; internal Point Point; }
    private static readonly ConditionalWeakTable<IWindow, Click> Clicks = new();
    public static bool Handle(IWindow window, object source, WindowChromeRole role, PointerEventArgs pointer)
    {
        if (window.IsFullScreen || window.IsInputTransparent || pointer.Phase != PointerPhase.Pressed || role is WindowChromeRole.Auto or WindowChromeRole.Client) return false;
        if (role == WindowChromeRole.Drag && pointer.Button == MouseButton.Right)
            return Invoke(window, new(WindowChromeAction.SystemMenu, role, pointer));
        if (pointer.Button != MouseButton.Left) return false;
        if (role != WindowChromeRole.Drag)
            return window.ResizeMode == ResizeMode.CanResize && window.WindowState != WindowState.Maximized &&
                Invoke(window, new(WindowChromeAction.Resize, role, pointer));
        var settings = new WindowChromeRequest(WindowChromeAction.Settings, role, pointer);
        Invoke(window, settings);
        var click = Clicks.GetOrCreateValue(window);
        var now = MxuiApplication.Timestamp();
        var point = new Point(pointer.X ?? 0, pointer.Y ?? 0);
        var elapsed = (now - click.Time) * 1000d / System.Diagnostics.Stopwatch.Frequency;
        var twice = ReferenceEquals(click.Source, source) && elapsed <= settings.DoubleClickMilliseconds &&
            Math.Abs(click.Point.X - point.X) <= settings.DoubleClickDistance && Math.Abs(click.Point.Y - point.Y) <= settings.DoubleClickDistance;
        click.Source = source; click.Time = twice ? 0 : now; click.Point = point;
        if (twice)
        {
            if (Invoke(window, new(WindowChromeAction.DoubleClick, role, pointer))) return true;
            if ((WindowTitleBarPolicy.Enabled(window) & WindowCaptionButtons.Maximize) != 0)
                window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            pointer.ReleaseNativeCapture?.Invoke(); return true;
        }
        return window.TryBeginMove(pointer);
    }
    private static bool Invoke(IWindow window, WindowChromeRequest request)
    {
        window.Handler?.Invoke(WindowChromeRequest.Command, request); request.TrySetResult(false);
        if (request.Result && request.Action != WindowChromeAction.Settings) request.Pointer.ReleaseNativeCapture?.Invoke();
        return request.Result;
    }
}
