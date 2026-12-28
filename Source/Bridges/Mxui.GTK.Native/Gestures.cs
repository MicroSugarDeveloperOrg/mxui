using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

// Each gtk_gesture_*_new gives the caller one full reference. GTK removes
// the controller on final unref. GClosure owns only a weak link to this sink.
internal sealed unsafe class Gestures : IDisposable
{
    private IntPtr zoom, rotate, drag, press;
    private readonly Action<double> pinch, turn;
    private readonly Action<double, double> pan;
    private readonly Action hold;

    internal Gestures(IntPtr widget, Action<double> pinch, Action<double> turn,
        Action<double, double> pan, Action hold)
    {
        GtkThread.Check();
        this.pinch = pinch;
        this.turn = turn;
        this.pan = pan;
        this.hold = hold;
        var weak = new WeakReference<Gestures>(this);
        try
        {
            zoom = Abi.gtk_gesture_zoom_new(widget);
            rotate = Abi.gtk_gesture_rotate_new(widget);
            drag = Abi.gtk_gesture_drag_new(widget);
            press = Abi.gtk_gesture_long_press_new(widget);
            Connect(zoom, "scale-changed", OnePointer);
            Connect(rotate, "angle-changed", TwoPointer);
            Connect(drag, "drag-update", TwoPointer);
            Connect(press, "pressed", TwoPointer);
        }
        catch { Dispose(); throw; }

        void Connect(IntPtr source, string name, IntPtr callback)
        {
            if (source == IntPtr.Zero || Callbacks.Connect(source, name, callback, weak) == UIntPtr.Zero)
                throw new InvalidOperationException("Cannot connect " + name);
        }
    }

    public void Dispose()
    {
        GtkThread.Check();
        Release(ref press);
        Release(ref drag);
        Release(ref rotate);
        Release(ref zoom);
    }

    private static void Release(ref IntPtr source)
    {
        var owned = source;
        source = IntPtr.Zero;
        if (owned != IntPtr.Zero) Abi.g_object_unref(owned);
    }

#if NET7_0_OR_GREATER
    private static readonly IntPtr OnePointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, double, IntPtr, void>)&One;
    private static readonly IntPtr TwoPointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, double, double, IntPtr, void>)&Two;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Single(IntPtr source, double scale, IntPtr data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Pair(IntPtr source, double x, double y, IntPtr data);
    private static readonly Single SingleRoot = One;
    private static readonly Pair PairRoot = Two;
    private static readonly IntPtr OnePointer = Marshal.GetFunctionPointerForDelegate(SingleRoot);
    private static readonly IntPtr TwoPointer = Marshal.GetFunctionPointerForDelegate(PairRoot);
#endif
    private static void One(IntPtr source, double scale, IntPtr data) => Dispatch(source, scale, 0, data);

#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static void Two(IntPtr source, double x, double y, IntPtr data) => Dispatch(source, x, y, data);

    private static void Dispatch(IntPtr source, double x, double y, IntPtr data)
    {
        try
        {
            var weak = (WeakReference<Gestures>)GCHandle.FromIntPtr(data).Target!;
            if (!weak.TryGetTarget(out var target)) return;
            if (source == target.zoom) target.pinch(Abi.gtk_gesture_zoom_get_scale_delta(source));
            else if (source == target.rotate) target.turn(Abi.gtk_gesture_rotate_get_angle_delta(source));
            else if (source == target.drag) target.pan(x, y);
            else if (source == target.press) target.hold();
        }
        catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.ToString()); }
    }
}
