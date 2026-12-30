using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.PlatformInput;

internal static class WindowsWindowChrome
{
    internal static void Handle(nint window, IWindow model, WindowChromeRequest request, double scale)
    {
        if (request.Action == WindowChromeAction.Settings)
        {
            request.DoubleClickMilliseconds = GetDoubleClickTime();
            request.DragDistance = Math.Max(GetSystemMetrics(68), GetSystemMetrics(69)) / Math.Max(1, scale);
            request.DoubleClickDistance = Math.Max(GetSystemMetrics(36), GetSystemMetrics(37)) / Math.Max(1, scale);
            request.TrySetResult(true); return;
        }
        if (request.Action == WindowChromeAction.Resize)
        {
            var hit = request.Role switch { WindowChromeRole.Left => 10, WindowChromeRole.Top => 12,
                WindowChromeRole.Right => 11, WindowChromeRole.Bottom => 15, WindowChromeRole.TopLeft => 13,
                WindowChromeRole.TopRight => 14, WindowChromeRole.BottomLeft => 16, WindowChromeRole.BottomRight => 17, _ => 0 };
            if (hit == 0) return;
            ReleaseCapture(); request.TrySetResult(true);
            SendMessage(window, 0xA1, hit, unchecked((nint)(long)GetMessagePos())); return;
        }
        if (request.Action == WindowChromeAction.DoubleClick)
        {
            if ((WindowTitleBarPolicy.Enabled(model) & WindowCaptionButtons.Maximize) != 0)
                model.WindowState = model.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            request.TrySetResult(true); return;
        }
        var menu = GetSystemMenu(window, false);
        if (menu == 0 || !GetCursorPos(out var point)) return;
        var enabled = WindowTitleBarPolicy.Enabled(model);
        EnableMenuItem(menu, 0xF060, (enabled & WindowCaptionButtons.Close) != 0 ? 0u : 1u);
        EnableMenuItem(menu, 0xF020, (enabled & WindowCaptionButtons.Minimize) != 0 ? 0u : 1u);
        EnableMenuItem(menu, 0xF030, (enabled & WindowCaptionButtons.Maximize) != 0 ? 0u : 1u);
        var command = TrackPopupMenu(menu, 0x100 | 2, point.X, point.Y, 0, window, 0);
        if (command != 0) PostMessage(window, 0x112, (nint)command, 0);
        request.TrySetResult(true);
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [DllImport("user32.dll")] private static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int metric);
    [DllImport("user32.dll")] private static extern uint GetMessagePos();
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern nint SendMessage(nint window, uint message, nint value, nint point);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")] private static extern bool PostMessage(nint window, uint message, nint value, nint point);
    [DllImport("user32.dll")] private static extern nint GetSystemMenu(nint window, bool revert);
    [DllImport("user32.dll")] private static extern uint EnableMenuItem(nint menu, uint item, uint flags);
    [DllImport("user32.dll")] private static extern uint TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint window, nint bounds);
}
