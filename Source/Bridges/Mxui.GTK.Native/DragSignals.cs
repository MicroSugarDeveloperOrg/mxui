using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native;

// All GdkDragContext and GtkSelectionData pointers are borrowed for this invocation only.
// An exception must never cross the C ABI. A failed boolean callback leaves the event unhandled.
internal static unsafe class DragSignals
{
    internal static void Disconnect(IntPtr widget, ref UIntPtr id)
    {
        if (widget != IntPtr.Zero && id != UIntPtr.Zero && Abi.g_signal_handler_is_connected(widget, id) != 0)
            Abi.g_signal_handler_disconnect(widget, id);
        id = UIntPtr.Zero;
    }

    private static void Report(Exception error) => System.Diagnostics.Trace.TraceError(error.ToString());

    internal static UIntPtr Motion(IntPtr widget, Func<IntPtr, int, int, uint, bool> handler) =>
        Callbacks.Connect(widget, "drag-motion", MotionPointer, handler, after: true);

#if NET7_0_OR_GREATER
    private static readonly IntPtr MotionPointer =
        (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int, uint, IntPtr, int>)&OnMotion;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int MotionCallback(IntPtr source, IntPtr context, int x, int y, uint time, IntPtr data);
    private static readonly MotionCallback MotionRoot = OnMotion;
    private static readonly IntPtr MotionPointer = Marshal.GetFunctionPointerForDelegate(MotionRoot);
#endif
    private static int OnMotion(IntPtr source, IntPtr context, int x, int y, uint time, IntPtr data)
    {
        try
        {
            var handler = (Func<IntPtr, int, int, uint, bool>)GCHandle.FromIntPtr(data).Target!;
            return handler(context, x, y, time) ? 1 : 0;
        }
        catch (Exception ex) { Report(ex); return 0; }
    }

    internal static UIntPtr Drop(IntPtr widget, Func<IntPtr, int, int, uint, bool> handler) =>
        Callbacks.Connect(widget, "drag-drop", DropPointer, handler, after: true);

#if NET7_0_OR_GREATER
    private static readonly IntPtr DropPointer =
        (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int, uint, IntPtr, int>)&OnDrop;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DropCallback(IntPtr source, IntPtr context, int x, int y, uint time, IntPtr data);
    private static readonly DropCallback DropRoot = OnDrop;
    private static readonly IntPtr DropPointer = Marshal.GetFunctionPointerForDelegate(DropRoot);
#endif
    private static int OnDrop(IntPtr source, IntPtr context, int x, int y, uint time, IntPtr data)
    {
        try
        {
            var handler = (Func<IntPtr, int, int, uint, bool>)GCHandle.FromIntPtr(data).Target!;
            return handler(context, x, y, time) ? 1 : 0;
        }
        catch (Exception ex) { Report(ex); return 0; }
    }

    internal static UIntPtr Leave(IntPtr widget, Action<IntPtr, uint> handler) =>
        Callbacks.Connect(widget, "drag-leave", LeavePointer, handler, after: true);

#if NET7_0_OR_GREATER
    private static readonly IntPtr LeavePointer =
        (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, IntPtr, void>)&OnLeave;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void LeaveCallback(IntPtr source, IntPtr context, uint time, IntPtr data);
    private static readonly LeaveCallback LeaveRoot = OnLeave;
    private static readonly IntPtr LeavePointer = Marshal.GetFunctionPointerForDelegate(LeaveRoot);
#endif
    private static void OnLeave(IntPtr source, IntPtr context, uint time, IntPtr data)
    {
        try
        {
            var handler = (Action<IntPtr, uint>)GCHandle.FromIntPtr(data).Target!;
            handler(context, time);
        }
        catch (Exception ex) { Report(ex); }
    }

    internal static UIntPtr Received(IntPtr widget, Action<IntPtr, int, int, IntPtr, uint, uint> handler) =>
        Callbacks.Connect(widget, "drag-data-received", ReceivedPointer, handler, after: true);

#if NET7_0_OR_GREATER
    private static readonly IntPtr ReceivedPointer =
        (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int, IntPtr, uint, uint, IntPtr, void>)&OnReceived;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ReceivedCallback(IntPtr source, IntPtr context, int x, int y, IntPtr selection, uint info, uint time, IntPtr data);
    private static readonly ReceivedCallback ReceivedRoot = OnReceived;
    private static readonly IntPtr ReceivedPointer = Marshal.GetFunctionPointerForDelegate(ReceivedRoot);
#endif
    private static void OnReceived(IntPtr source, IntPtr context, int x, int y, IntPtr selection, uint info, uint time, IntPtr data)
    {
        try
        {
            var handler = (Action<IntPtr, int, int, IntPtr, uint, uint>)GCHandle.FromIntPtr(data).Target!;
            handler(context, x, y, selection, info, time);
        }
        catch (Exception ex) { Report(ex); }
    }

    internal static UIntPtr Get(IntPtr widget, Action<IntPtr, IntPtr, uint, uint> handler) =>
        Callbacks.Connect(widget, "drag-data-get", GetPointer, handler, after: true);

#if NET7_0_OR_GREATER
    private static readonly IntPtr GetPointer =
        (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, uint, uint, IntPtr, void>)&OnGet;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void GetCallback(IntPtr source, IntPtr context, IntPtr selection, uint info, uint time, IntPtr data);
    private static readonly GetCallback GetRoot = OnGet;
    private static readonly IntPtr GetPointer = Marshal.GetFunctionPointerForDelegate(GetRoot);
#endif
    private static void OnGet(IntPtr source, IntPtr context, IntPtr selection, uint info, uint time, IntPtr data)
    {
        try
        {
            var handler = (Action<IntPtr, IntPtr, uint, uint>)GCHandle.FromIntPtr(data).Target!;
            handler(context, selection, info, time);
        }
        catch (Exception ex) { Report(ex); }
    }

    internal static UIntPtr Failed(IntPtr widget, Func<IntPtr, int, bool> handler) =>
        Callbacks.Connect(widget, "drag-failed", FailedPointer, handler, after: true);

#if NET7_0_OR_GREATER
    private static readonly IntPtr FailedPointer =
        (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, IntPtr, int>)&OnFailed;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int FailedCallback(IntPtr source, IntPtr context, int result, IntPtr data);
    private static readonly FailedCallback FailedRoot = OnFailed;
    private static readonly IntPtr FailedPointer = Marshal.GetFunctionPointerForDelegate(FailedRoot);
#endif
    private static int OnFailed(IntPtr source, IntPtr context, int result, IntPtr data)
    {
        try
        {
            var handler = (Func<IntPtr, int, bool>)GCHandle.FromIntPtr(data).Target!;
            return handler(context, result) ? 1 : 0;
        }
        catch (Exception ex) { Report(ex); return 0; }
    }
}
