using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.PlatformInput;

/// <summary>Changes one window's topmost state without changing related windows.</summary>
/// <remarks>When a window leaves the topmost band, Win32 also makes its owners and their other
/// owned windows non-topmost. A sibling that still requests <c>TopMost</c> would silently lose it
/// and not regain it when the window returns. Windows of this process that were topmost before
/// the change, other than the target, are restored bottom to top to keep their order.</remarks>
internal static class WindowsTopMostBand
{
    private const int WS_EX_TOPMOST = 0x8;
    private const int GWL_EXSTYLE = -20;
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;

    internal static void Set(nint window, bool topMost, Action apply)
    {
        if (topMost || window == 0)
        {
            apply();
            return;
        }
        var before = TopMostWindowsOfThisProcess();
        apply();
        for (var index = before.Count - 1; index >= 0; index--)
        {
            var other = before[index];
            if (other != window && IsWindow(other) && !IsTopMost(other))
                SetWindowPos(other, -1, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
    }

    internal static bool IsTopMost(nint window) => (GetWindowLongPtrW(window, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;

    // Top to bottom, as EnumWindows reports them.
    private static List<nint> TopMostWindowsOfThisProcess()
    {
        var process = (uint)Environment.ProcessId;
        var windows = new List<nint>();
        EnumWindowsProc callback = (window, _) =>
        {
            GetWindowThreadProcessId(window, out var owner);
            if (owner == process && IsTopMost(window)) windows.Add(window);
            return true;
        };
        EnumWindows(callback, 0);
        GC.KeepAlive(callback);
        return windows;
    }

    private delegate bool EnumWindowsProc(nint window, nint state);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, nint state);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
}
