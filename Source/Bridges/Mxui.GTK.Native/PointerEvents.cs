using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Gdk;

/// <summary>Scroll information copied from a borrowed GdkEventScroll during dispatch.</summary>
public sealed unsafe class EventScroll
{
    internal readonly int Direction;
    internal readonly bool IsTouchpad;
    internal readonly double DeltaX, DeltaY;

    public EventScroll(IntPtr handle)
    {
        if (handle == IntPtr.Zero) throw new ArgumentNullException(nameof(handle));
        int direction = 0;
        if (Abi.gdk_event_get_scroll_direction(handle, (IntPtr)(&direction)) != 0)
        {
            Direction = direction;
            return;
        }
        double x = 0, y = 0;
        if (Abi.gdk_event_get_scroll_deltas(handle, (IntPtr)(&x), (IntPtr)(&y)) == 0)
            throw new ArgumentException("Expected a GdkEventScroll.", nameof(handle));
        Direction = 4; // GDK_SCROLL_SMOOTH
        // Smooth deltas can also come from a discrete mouse on Wayland.
        const int Touchpad = 6; // GDK_SOURCE_TOUCHPAD
        var source = Abi.gdk_event_get_source_device(handle);
        IsTouchpad = source != IntPtr.Zero && Abi.gdk_device_get_source(source) == Touchpad;
        DeltaX = x;
        DeltaY = y;
    }
}

internal readonly unsafe ref struct PointerEvent
{
    internal readonly IntPtr Handle;
    internal readonly double X, Y;
    internal PointerEvent(IntPtr handle)
    {
        Handle = handle;
        double x = 0, y = 0;
        Abi.gdk_event_get_coords(handle, (IntPtr)(&x), (IntPtr)(&y));
        X = x;
        Y = y;
    }

    internal uint Time => Abi.gdk_event_get_time(Handle);
    internal uint Button
    {
        get { uint value = 0; Abi.gdk_event_get_button(Handle, (IntPtr)(&value)); return value; }
    }
    internal uint State
    {
        get { uint value = 0; Abi.gdk_event_get_state(Handle, (IntPtr)(&value)); return value; }
    }
}

// The managed subscriber owns the connection. Native closures must not root a detached view.
internal sealed unsafe class EventSignal
{
    private readonly Func<IntPtr, bool> handler;
    private UIntPtr id;
    internal UIntPtr Id => id;
    internal EventSignal(IntPtr widget, string name, Func<IntPtr, bool> handler, bool after = true)
    {
        this.handler = handler;
        id = Callbacks.Connect(widget, name, Pointer, new WeakReference<EventSignal>(this), after);
        if (id == UIntPtr.Zero) throw new InvalidOperationException("Could not connect " + name);
    }

    internal void Disconnect(IntPtr widget)
    {
        if (widget != IntPtr.Zero && id != UIntPtr.Zero && Abi.g_signal_handler_is_connected(widget, id) != 0)
            Abi.g_signal_handler_disconnect(widget, id);
        id = UIntPtr.Zero;
    }

#if NET7_0_OR_GREATER
    private static readonly IntPtr Pointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int>)&Dispatch;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Callback(IntPtr source, IntPtr ev, IntPtr data);
    private static readonly Callback Root = Dispatch;
    private static readonly IntPtr Pointer = Marshal.GetFunctionPointerForDelegate(Root);
#endif
    private static int Dispatch(IntPtr source, IntPtr ev, IntPtr data)
    {
        try
        {
            var weak = (WeakReference<EventSignal>)GCHandle.FromIntPtr(data).Target!;
            return weak.TryGetTarget(out var connection) && connection.id != UIntPtr.Zero && connection.handler(ev) ? 1 : 0;
        }
        catch (Exception error) { System.Diagnostics.Trace.TraceError(error.ToString()); return 0; }
    }
}

// Only an in-flight button press can initiate a native title-bar operation.
// Never pass a retained GdkEvent pointer back to GTK after signal dispatch.
internal sealed class ButtonPress(IntPtr handle)
{
    internal IntPtr Handle { get; private set; } = handle;
    internal void Invalidate() => Handle = IntPtr.Zero;
}
