using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Gdk;

// GDK has no destroy notifier for filters. Keep the exact window, callback and
// user data alive as a unit until the handler detaches from this realization.
internal sealed unsafe class WindowFilter : IDisposable
{
#if NET7_0_OR_GREATER
    private static readonly IntPtr Callback = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int>)&Dispatch;
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Filter(IntPtr message, IntPtr evt, IntPtr data);
    private static readonly Filter Root = Dispatch;
    private static readonly IntPtr Callback = Marshal.GetFunctionPointerForDelegate(Root);
#endif
    private readonly Action<IntPtr> observe;
    private GCHandle token;
    internal IntPtr Surface { get; private set; }

    internal WindowFilter(IntPtr surface, Action<IntPtr> observe)
    {
        GtkThread.Check();
        // NULL registers a process-wide filter.
        if (surface == IntPtr.Zero) throw new ArgumentNullException(nameof(surface));
        this.observe = observe;
        token = GCHandle.Alloc(new WeakReference<WindowFilter>(this));
        try
        {
            Surface = Abi.g_object_ref(surface);
            Abi.gdk_window_add_filter(Surface, Callback, GCHandle.ToIntPtr(token));
        }
        catch
        {
            token.Free();
            if (Surface != IntPtr.Zero) Abi.g_object_unref(Surface);
            throw;
        }
    }

    public void Dispose()
    {
        GtkThread.Check();
        var surface = Surface;
        if (surface == IntPtr.Zero) return;
        Surface = IntPtr.Zero;
        Abi.gdk_window_remove_filter(surface, Callback, GCHandle.ToIntPtr(token));
        token.Free();
        Abi.g_object_unref(surface);
    }

#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static int Dispatch(IntPtr message, IntPtr evt, IntPtr data)
    {
        try
        {
            var weak = (WeakReference<WindowFilter>)GCHandle.FromIntPtr(data).Target!;
            if (weak.TryGetTarget(out var filter)) filter.observe(message);
        }
        catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.ToString()); }
        return 0; // GDK_FILTER_CONTINUE
    }
}
