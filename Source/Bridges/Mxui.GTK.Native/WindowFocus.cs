using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

// GtkWidget::focus-out-event takes a borrowed GdkEventFocus* and returns gboolean.
// Do not let a signal closure keep the managed WindowHandler (and window) alive.
internal sealed unsafe class WindowFocus : IDisposable
{
    private readonly Window window;
    private readonly Action lost;
    private UIntPtr id;

    internal WindowFocus(Window window, Action lost)
    {
        this.window = window;
        this.lost = lost;
        id = Callbacks.Connect(window.Handle, "focus-out-event", Pointer,
            new WeakReference<WindowFocus>(this), after: true);
        if (id == UIntPtr.Zero) throw new InvalidOperationException("Cannot observe window focus.");
    }

    public void Dispose()
    {
        window.Disconnect(id);
        id = UIntPtr.Zero;
    }

#if NET7_0_OR_GREATER
    private static readonly IntPtr Pointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int>)&OnLost;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Callback(IntPtr source, IntPtr focus, IntPtr data);
    private static readonly Callback Root = OnLost;
    private static readonly IntPtr Pointer = Marshal.GetFunctionPointerForDelegate(Root);
#endif
    private static int OnLost(IntPtr source, IntPtr focus, IntPtr data)
    {
        try
        {
            var weak = (WeakReference<WindowFocus>)GCHandle.FromIntPtr(data).Target!;
            if (weak.TryGetTarget(out var subscription) && subscription.id != UIntPtr.Zero)
                subscription.lost();
        }
        catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.ToString()); }
        return 0;
    }
}
