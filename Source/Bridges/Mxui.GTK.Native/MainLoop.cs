using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native;

// GLib owns the GCHandle from registration until GDestroyNotify, including
// cancellation before dispatch and source removal inside the callback.
internal static unsafe class MainLoop
{
    internal static uint Idle(Func<bool> tick) => Add(null, tick);
    internal static uint HighIdle(Func<bool> tick) => Add(null, tick, 100);
    internal static uint Timeout(uint milliseconds, Func<bool> tick) => Add(milliseconds, tick);
    internal static void Remove(uint id) => Abi.g_source_remove(id);

    private static uint Add(uint? milliseconds, Func<bool> tick, int idlePriority = 200)
    {
        var data = Callbacks.Retain(tick ?? throw new ArgumentNullException(nameof(tick)));
        try
        {
            return milliseconds.HasValue
                ? Abi.g_timeout_add_full(0, milliseconds.Value, InvokePointer, data, ReleasePointer)
                : Abi.g_idle_add_full(idlePriority, InvokePointer, data, ReleasePointer);
        }
        catch { GCHandle.FromIntPtr(data).Free(); throw; }
    }

    internal static uint AddTick(IntPtr widget, Func<bool> callback)
    {
        var data = Callbacks.Retain(callback);
        try { return Abi.gtk_widget_add_tick_callback(widget, TickPointer, data, ReleasePointer); }
        catch { GCHandle.FromIntPtr(data).Free(); throw; }
    }

#if NET7_0_OR_GREATER
    private static readonly IntPtr TickPointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int>)&OnTick;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Tick(IntPtr widget, IntPtr clock, IntPtr data);
    private static readonly Tick TickRoot = OnTick;
    private static readonly IntPtr TickPointer = Marshal.GetFunctionPointerForDelegate(TickRoot);
#endif
    private static int OnTick(IntPtr widget, IntPtr clock, IntPtr data) => Dispatch(data);

#if NET7_0_OR_GREATER
    private static readonly IntPtr InvokePointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, int>)&Invoke;
    private static readonly IntPtr ReleasePointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, void>)&Release;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Source(IntPtr data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Destroy(IntPtr data);
    private static readonly Source InvokeRoot = Invoke;
    private static readonly Destroy ReleaseRoot = Release;
    private static readonly IntPtr InvokePointer = Marshal.GetFunctionPointerForDelegate(InvokeRoot);
    private static readonly IntPtr ReleasePointer = Marshal.GetFunctionPointerForDelegate(ReleaseRoot);
#endif
    private static int Invoke(IntPtr data) => Dispatch(data);

    private static int Dispatch(IntPtr data)
    {
        try { return ((Func<bool>)GCHandle.FromIntPtr(data).Target!)() ? 1 : 0; }
        catch (Exception error) { System.Diagnostics.Trace.TraceError(error.ToString()); return 0; }
    }

#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static void Release(IntPtr data) => GCHandle.FromIntPtr(data).Free();
}
