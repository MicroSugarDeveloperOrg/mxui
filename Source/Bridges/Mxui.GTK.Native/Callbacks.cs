using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native;

// g_signal_connect_data owns the closure until GClosureNotify, including reentrant disconnect.
// GAsyncReadyCallback has no destroy parameter. Its single completion owns the token instead.
internal static unsafe class Callbacks
{
#if NET7_0_OR_GREATER
    private static readonly IntPtr Simple = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&OnSimple;
    private static readonly IntPtr PropertyNotify = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&OnNotify;
    internal static readonly IntPtr DestroyNotify = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Destroy;
    internal static readonly IntPtr AsyncReady = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Complete;
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Notify(IntPtr data, IntPtr closure);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Ready(IntPtr source, IntPtr result, IntPtr data);
    private static readonly Ready notify = OnNotify;
    private static readonly Notify simple = OnSimple;
    private static readonly IntPtr Simple = Marshal.GetFunctionPointerForDelegate(simple);
    private static readonly Notify destroy = Destroy;
    private static readonly Ready ready = Complete;
    internal static readonly IntPtr DestroyNotify = Marshal.GetFunctionPointerForDelegate(destroy);
    internal static readonly IntPtr AsyncReady = Marshal.GetFunctionPointerForDelegate(ready);

    private static readonly IntPtr PropertyNotify = Marshal.GetFunctionPointerForDelegate(notify);
#endif

    // notify::property has the same pointer shape as GAsyncReadyCallback, but is multi-shot.
    internal static UIntPtr ConnectNotify(IntPtr source, string property, Operation observer) =>
        Connect(source, "notify::" + property, PropertyNotify, observer);

    // owner-change and monitor signals pass a borrowed argument before user data.
    internal static UIntPtr ConnectWithArgument(IntPtr source, string signal, Operation observer, bool after = false) =>
        Connect(source, signal, PropertyNotify, observer, after);

    internal static UIntPtr ConnectSimple(IntPtr source, string name, Operation observer, bool after = false) =>
        Connect(source, name, Simple, observer, after);

    internal static UIntPtr Connect(IntPtr source, string name, IntPtr callback, object observer, bool after = false)
    {
        GtkThread.Check();
        fixed (byte* signal = Utf8.Terminated(name))
        {
            var data = Retain(observer);
            try
            {
                return Abi.g_signal_connect_data(source, (IntPtr)signal, callback,
                    data, DestroyNotify, after ? 1 : 0);
            }
            catch
            {
                GCHandle.FromIntPtr(data).Free();
                throw;
            }
        }
    }

#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static void OnNotify(IntPtr source, IntPtr spec, IntPtr data) =>
        ((Operation)GCHandle.FromIntPtr(data).Target!).Run(source, spec);

#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static void OnSimple(IntPtr source, IntPtr data) =>
        ((Operation)GCHandle.FromIntPtr(data).Target!).Run(source, IntPtr.Zero);

    internal static IntPtr Retain(object state) => GCHandle.ToIntPtr(GCHandle.Alloc(state));
#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static void Destroy(IntPtr data, IntPtr closure) => GCHandle.FromIntPtr(data).Free();

    internal sealed class Operation(Action<IntPtr, IntPtr> finish, Action<Exception> error)
    {
        internal void Run(IntPtr source, IntPtr result)
        {
            try { finish(source, result); }
            catch (Exception ex)
            {
                try { error(ex); }
                catch (Exception failure) { System.Diagnostics.Debug.WriteLine(failure); }
            }
        }
    }

#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static void Complete(IntPtr source, IntPtr result, IntPtr data)
    {
        var token = GCHandle.FromIntPtr(data);
        try { ((Operation)token.Target!).Run(source, result); }
        finally { token.Free(); }
    }

    // Consume the GError** result of a finish call. Signal GError* parameters are borrowed.
    internal static string? TakeError(ref IntPtr error)
    {
        var owned = error;
        error = IntPtr.Zero;
        if (owned == IntPtr.Zero) return null;
        try { return Utf8.Read(Marshal.ReadIntPtr(owned, 8)); }
        finally { Abi.g_error_free(owned); }
    }
}
