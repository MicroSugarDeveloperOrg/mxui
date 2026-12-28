using System.ComponentModel;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.Rendering.NativeWindows;

/// <summary>Input-transparent HWND for toolkits without per-widget native windows (GTK4).
/// Owns no input/semantics. Its parent and all calls belong to the toolkit UI thread.</summary>
public sealed class NativeCompositionChildWindow : IDisposable
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private static readonly SubclassProc Callback = WindowProc;
    public nint Handle { get; private set; }
    private (int X, int Y, int Width, int Height)? _frame;
    private (int X, int Y, int Width, int Height)? _clip;
    public NativeCompositionChildWindow(nint parent)
    {
        if (!WindowsIndependentCompositionFeature.IsAvailable || parent == 0) throw new NotSupportedException("A live Win32 parent is required.");
        Handle = CreateWindowExW(0x00200000 | 0x20 | 0x08000000, "STATIC", "", 0x40000000 | 0x10000000, 0, 0, 1, 1, parent, 0, 0, 0);
        if (Handle == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (!SetWindowSubclass(Handle, Callback, 0x4d58, 0)) { Dispose(); throw new Win32Exception("Could not install input-transparent native layer."); }
    }
    public void SetFrame(int x, int y, int width, int height)
    { Check(); if (_frame == (x, y, width, height)) return; if (!SetWindowPos(Handle, 0, x, y, Math.Max(1, width), Math.Max(1, height), 0x10)) throw new Win32Exception(Marshal.GetLastWin32Error()); _frame = (x, y, width, height); }
    public void SetClip(int x, int y, int width, int height)
    {
        Check(); if (_clip == (x, y, width, height)) return;
        var region = CreateRectRgn(x, y, checked(x + Math.Max(0, width)), checked(y + Math.Max(0, height)));
        if (region == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (SetWindowRgn(Handle, region, true) == 0) { var error = Marshal.GetLastWin32Error(); DeleteObject(region); throw new Win32Exception(error); }
        _clip = (x, y, width, height); // Window now owns the region.
    }
    private void Check() { if (Environment.CurrentManagedThreadId != _thread) throw new InvalidOperationException("Child window belongs to its toolkit thread."); if (Handle == 0) throw new ObjectDisposedException(nameof(NativeCompositionChildWindow)); }
    public void Dispose()
    {
        if (Handle == 0) return; Check(); var hwnd = Handle; Handle = 0;
        RemoveWindowSubclass(hwnd, Callback, 0x4d58);
        // Parent destruction may already have released the child before GTK's
        // unrealize notification. This is not another close-time exception.
        if (IsWindow(hwnd) && !DestroyWindow(hwnd) && IsWindow(hwnd)) throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    private static nint WindowProc(nint hwnd, uint message, nuint wParam, nint lParam, nuint id, nuint data)
        => message == 0x84 ? -1 : DefSubclassProc(hwnd, message, wParam, lParam);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate nint SubclassProc(nint hwnd, uint message, nuint wParam, nint lParam, nuint id, nuint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)] private static extern nint CreateWindowExW(uint extended, string type, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32.dll", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("comctl32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowSubclass(nint hwnd, SubclassProc callback, nuint id, nuint data);
    [DllImport("comctl32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool RemoveWindowSubclass(nint hwnd, SubclassProc callback, nuint id);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint hwnd, uint message, nuint wParam, nint lParam);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteObject(nint value);
    [DllImport("user32.dll", SetLastError = true)] private static extern int SetWindowRgn(nint window, nint region, [MarshalAs(UnmanagedType.Bool)] bool redraw);
}
