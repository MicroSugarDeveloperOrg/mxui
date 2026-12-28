using System;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Gdk;

// GTK3 publishes these two records in gdkevents.h. Copy scalar fields while
// dispatching. The window field is borrowed, never retained or released.
internal static unsafe class WindowEvents
{
    [StructLayout(LayoutKind.Sequential)]
    private struct ConfigureEvent
    {
        internal int Type;
        internal IntPtr Window;
        internal sbyte SendEvent;
        internal int X, Y, Width, Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StateEvent
    {
        internal int Type;
        internal IntPtr Window;
        internal sbyte SendEvent;
        internal uint ChangedMask, NewState;
    }

    internal static (int X, int Y, int Width, int Height) Configure(IntPtr handle)
    {
        var value = (ConfigureEvent*)handle;
        return (value->X, value->Y, value->Width, value->Height);
    }

    internal static uint State(IntPtr handle) => ((StateEvent*)handle)->NewState;

    internal static (uint Key, uint State) KeyEvent(IntPtr handle)
    {
        uint key = 0, state = 0;
        Abi.gdk_event_get_keyval(handle, (IntPtr)(&key));
        Abi.gdk_event_get_state(handle, (IntPtr)(&state));
        return (key, state);
    }
}

// Size-allocate has a borrowed rectangle. Map/unmap and realize/unrealize have no argument.
// Retain the connection in the handler, without keeping the handler alive through GObject.
internal sealed class WidgetSignal
{
    private readonly Action<IntPtr> notify;
    private UIntPtr id;

    internal WidgetSignal(IntPtr widget, string name, Action callback, bool after = true)
        : this(widget, name, _ => callback(), false, after) { }

    internal WidgetSignal(IntPtr widget, Action<IntPtr> allocated)
        : this(widget, "size-allocate", allocated, true) { }

    private WidgetSignal(IntPtr widget, string name, Action<IntPtr> callback, bool hasArgument, bool after = true)
    {
        notify = callback;
        var weak = new WeakReference<WidgetSignal>(this);
        var operation = new Callbacks.Operation((_, arg) =>
        {
            if (weak.TryGetTarget(out var signal) && signal.id != UIntPtr.Zero)
                signal.notify(arg);
        }, error => System.Diagnostics.Trace.TraceError(error.ToString()));
        id = hasArgument
            ? Callbacks.ConnectWithArgument(widget, name, operation, after: true)
            : Callbacks.ConnectSimple(widget, name, operation, after: after);
        if (id == UIntPtr.Zero) throw new InvalidOperationException("Could not connect " + name);
    }

    internal void Disconnect(IntPtr widget)
    {
        if (widget != IntPtr.Zero && id != UIntPtr.Zero && Abi.g_signal_handler_is_connected(widget, id) != 0)
            Abi.g_signal_handler_disconnect(widget, id);
        id = UIntPtr.Zero;
    }
}
