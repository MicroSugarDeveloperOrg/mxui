using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.PlatformInput;

/// <summary>A dispatcher-thread HWND subclass that does not depend on Windows Forms.</summary>
internal sealed unsafe class WindowsSubclass : IDisposable
{
    internal delegate void MessageHandler(ref Message message);

    internal struct Message(nint window, uint id, nint wParam, nint lParam)
    {
        internal readonly nint HWnd = window;
        internal readonly uint Msg = id;
        internal readonly nint WParam = wParam;
        internal readonly nint LParam = lParam;
        internal nint Result;
        internal bool Forwarded { get; private set; }

        internal void Forward()
        {
            Forwarded = true;
            Result = DefSubclassProc(HWnd, Msg, WParam, LParam);
        }
    }

    private readonly MessageHandler _handler;
    private GCHandle _lease;
    internal nint Handle { get; private set; }

    internal WindowsSubclass(nint window, MessageHandler handler)
    {
        _handler = handler;
        _lease = GCHandle.Alloc(this);
        var id = (nuint)(nint)GCHandle.ToIntPtr(_lease);
        if (!SetWindowSubclass(window, &Dispatch, id, 0))
        {
            _lease.Free();
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
        Handle = window;
    }

    public void Dispose() => Detach(destroying: false);

    private void Detach(bool destroying)
    {
        if (Handle == 0) return;
        var id = (nuint)(nint)GCHandle.ToIntPtr(_lease);
        if (!RemoveWindowSubclass(Handle, &Dispatch, id) && !destroying && IsWindow(Handle))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        Handle = 0;
        _lease.Free();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint Dispatch(nint window, uint id, nint wParam, nint lParam, nuint hook, nuint data)
    {
        var message = new Message(window, id, wParam, lParam);
        try
        {
            var subclass = (WindowsSubclass)GCHandle.FromIntPtr((nint)hook).Target!;
            if (id == 0x82) subclass.Detach(destroying: true); // WM_NCDESTROY
            subclass._handler(ref message);
        }
        catch (Exception error)
        {
            Trace.TraceError(error.ToString());
            if (!message.Forwarded) message.Forward();
        }
        return message.Result;
    }

    [DllImport("comctl32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowSubclass(nint window, delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nuint, nuint, nint> callback, nuint id, nuint data);

    [DllImport("comctl32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveWindowSubclass(nint window, delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nuint, nuint, nint> callback, nuint id);

    [DllImport("comctl32.dll")]
    private static extern nint DefSubclassProc(nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(nint window);
}
