using System;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

/// <summary>GtkScrolledWindow with GTK-owned horizontal and vertical adjustments.</summary>
public sealed class ScrolledWindow : Widget
{
    private UIntPtr allocation, mapped, horizontalChanged, verticalChanged;
    private IntPtr horizontal, vertical;

    public ScrolledWindow() : base(Create(() => Abi.gtk_scrolled_window_new(IntPtr.Zero, IntPtr.Zero)),
        NativeOwnership.Transfer) { }

    internal ScrolledWindow(IntPtr? horizontalAdjustment, IntPtr? verticalAdjustment)
        : base(Create(() => Abi.gtk_scrolled_window_new(horizontalAdjustment ?? IntPtr.Zero, verticalAdjustment ?? IntPtr.Zero)),
            NativeOwnership.Transfer) { }

    internal void SetPolicy(int x, int y) => Abi.gtk_scrolled_window_set_policy(Handle, x, y);
    internal void QueueResize() => Abi.gtk_widget_queue_resize(Handle);
    internal double Horizontal
    {
        get => Abi.gtk_adjustment_get_value(Abi.gtk_scrolled_window_get_hadjustment(Handle));
        set => Set(Abi.gtk_scrolled_window_get_hadjustment(Handle), value);
    }
    internal double Vertical
    {
        get => Abi.gtk_adjustment_get_value(Abi.gtk_scrolled_window_get_vadjustment(Handle));
        set => Set(Abi.gtk_scrolled_window_get_vadjustment(Handle), value);
    }

    private static void Set(IntPtr adjustment, double value)
    {
        if (Abi.gtk_adjustment_get_value(adjustment) != value)
            Abi.gtk_adjustment_set_value(adjustment, value);
    }

    internal void Observe(Action onAllocate, Action onMap, Action onChange, Action<Exception> error)
    {
        StopObserving();
        try
        {
            allocation = Callbacks.ConnectWithArgument(Handle, "size-allocate",
                new Callbacks.Operation((_, _) => onAllocate(), error), after: true);
            mapped = Callbacks.ConnectSimple(Handle, "map", new Callbacks.Operation((_, _) => onMap(), error), after: true);
            // The application may replace an adjustment. Keep the original source valid until disconnect.
            horizontal = Abi.g_object_ref(Abi.gtk_scrolled_window_get_hadjustment(Handle));
            vertical = Abi.g_object_ref(Abi.gtk_scrolled_window_get_vadjustment(Handle));
            var changed = new Callbacks.Operation((_, _) => onChange(), error);
            horizontalChanged = Callbacks.ConnectSimple(horizontal, "value-changed", changed, after: true);
            verticalChanged = Callbacks.ConnectSimple(vertical, "value-changed", changed, after: true);
        }
        catch { StopObserving(); throw; }
    }

    internal void StopObserving()
    {
        Disconnect(allocation);
        Disconnect(mapped);
        Release(ref horizontal, ref horizontalChanged);
        Release(ref vertical, ref verticalChanged);
        allocation = mapped = UIntPtr.Zero;
    }

    private static void Release(ref IntPtr adjustment, ref UIntPtr id)
    {
        if (adjustment == IntPtr.Zero) return;
        if (id != UIntPtr.Zero && Abi.g_signal_handler_is_connected(adjustment, id) != 0)
            Abi.g_signal_handler_disconnect(adjustment, id);
        Abi.g_object_unref(adjustment);
        adjustment = IntPtr.Zero;
        id = UIntPtr.Zero;
    }

    internal override void BeforeRelease(IntPtr owned)
    {
        // Widget.Dispose clears its handle before calling us.
        if (allocation != UIntPtr.Zero && Abi.g_signal_handler_is_connected(owned, allocation) != 0)
            Abi.g_signal_handler_disconnect(owned, allocation);
        if (mapped != UIntPtr.Zero && Abi.g_signal_handler_is_connected(owned, mapped) != 0)
            Abi.g_signal_handler_disconnect(owned, mapped);
        StopObserving();
    }
}
