using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.WinUI;

// Shared with native contract tests. Only primitive Win32 ABI types; no dynamic callbacks.
internal sealed unsafe class WindowOverlayInterop : IDisposable
{
    private nint _window;
    private const nuint SubclassId = 0x4d584f56;
    internal WindowOverlayInterop(nint window, nint owner)
    {
        if (!SetWindowSubclass(window, &Procedure, SubclassId, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        _window = window;
        try
        {
            SetLong(window, -8, owner); // GWLP_HWNDPARENT: ownership, not WS_CHILD reparenting.
            var style = User32Interop.GetWindowLongPtr(window, User32Interop.GWL_EXSTYLE);
            SetLong(window, User32Interop.GWL_EXSTYLE, (style | 0x08000000 | 0x20 | 0x80) & ~0x40000);
        }
        catch { Dispose(); throw; }
    }
    private static void SetLong(nint window, int index, nint value)
    {
        Marshal.SetLastPInvokeError(0);
        if (User32Interop.SetWindowLongPtr(window,index,value)==0 && Marshal.GetLastPInvokeError()!=0)
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }
    internal static (int X, int Y) ScreenOrigin(nint owner, Rect bounds, double scale)
    {
        var point = new NativePoint { X = checked((int)Math.Round(bounds.X * scale)), Y = checked((int)Math.Round(bounds.Y * scale)) };
        if (!ClientToScreen(owner, ref point)) throw new Win32Exception(Marshal.GetLastWin32Error());
        return (point.X, point.Y);
    }
    internal void RaiseWithoutActivation()
    {
        // Topmost must not implicitly activate or reorder the owner while a native move loop runs.
        if (!SetWindowPos(_window, new nint(-1), 0, 0, 0, 0, 0x213)) throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    public void Dispose()
    {
        var window = _window; _window = 0;
        if (window != 0) RemoveWindowSubclass(window, &Procedure, SubclassId);
    }
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static nint Procedure(nint window, uint message, nuint wParam, nint lParam, nuint id, nint data)
    {
        if (message == 0x84) return -1; // HTTRANSPARENT
        if (message == 0x21) return 3;  // MA_NOACTIVATE
        if (message == 0x82) RemoveWindowSubclass(window, &Procedure, id);
        return DefSubclassProc(window, message, wParam, lParam);
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [DllImport("user32.dll", SetLastError=true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(nint window, ref NativePoint point);
    [DllImport("user32.dll", SetLastError=true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("comctl32.dll", SetLastError=true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowSubclass(nint window, delegate* unmanaged[Stdcall]<nint,uint,nuint,nint,nuint,nint,nint> callback, nuint id, nint data);
    [DllImport("comctl32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveWindowSubclass(nint window, delegate* unmanaged[Stdcall]<nint,uint,nuint,nint,nuint,nint,nint> callback, nuint id);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint window, uint message, nuint wParam, nint lParam);
}
