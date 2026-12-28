using System;
using MicroSugar.Mxui.GTK.Native.Gdk;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

// A GLArea can be borrowed by the input host and owned by a GPU host.
// Each attachment disconnects only its own callbacks.
internal sealed class SurfaceSignals : IDisposable
{
    private readonly IntPtr handle;
    private readonly WidgetSignal? realize, unrealize, map, unmap, allocate;
    private readonly Action scaled;
    private UIntPtr notify;

    internal SurfaceSignals(IntPtr widget, Action scale, Action? created = null, Action? lost = null, Action? changed = null)
    {
        handle = widget;
        scaled = scale;
        try
        {
            if (created != null) realize = new WidgetSignal(handle, "realize", created);
            if (lost != null) unrealize = new WidgetSignal(handle, "unrealize", lost);
            if (changed != null)
            {
                map = new WidgetSignal(handle, "map", changed);
                unmap = new WidgetSignal(handle, "unmap", changed);
                allocate = new WidgetSignal(handle, _ => changed());
            }
            var weak = new WeakReference<SurfaceSignals>(this);
            notify = Callbacks.ConnectNotify(handle, "scale-factor",
                new Callbacks.Operation((_, _) =>
                {
                    if (weak.TryGetTarget(out var target) && target.notify != UIntPtr.Zero) target.scaled();
                }, error => System.Diagnostics.Trace.TraceError(error.ToString())));
        }
        catch { Dispose(); throw; }
    }

    public void Dispose()
    {
        if (notify != UIntPtr.Zero && Abi.g_signal_handler_is_connected(handle, notify) != 0)
            Abi.g_signal_handler_disconnect(handle, notify);
        notify = UIntPtr.Zero;
        realize?.Disconnect(handle);
        unrealize?.Disconnect(handle);
        map?.Disconnect(handle);
        unmap?.Disconnect(handle);
        allocate?.Disconnect(handle);
    }
}
