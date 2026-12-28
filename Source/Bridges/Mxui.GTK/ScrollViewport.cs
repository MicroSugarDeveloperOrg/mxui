using MicroSugar.Mxui.GTK.Native.Gtk;

namespace MicroSugar.Mxui.GTK;

/// <summary>Paint ancestor backgrounds into GTK's independent viewport surface.</summary>
internal sealed class ScrollViewport : Widget
{
    private readonly Native.Gdk.EventSignal _draw;
    uint _restoreSource;
    internal ScrollViewport() : base(Create(() => Native.Abi.gtk_viewport_new(IntPtr.Zero, IntPtr.Zero)), Native.NativeOwnership.Transfer)
    {
        Native.GtkThread.Initialize();
        GtkPeers.Register(this);
        DisposeOnDestroy(GtkPeers.Report);
        _draw = new Native.Gdk.EventSignal(Handle, "draw", OnDrawn, after: false);
        Native.Abi.gtk_viewport_set_shadow_type(Handle, (int)ShadowType.None);
        var weak = new WeakReference<ScrollViewport>(this);
        Native.Callbacks.ConnectSimple(Handle, "map", new Native.Callbacks.Operation(
            (_, _) => { if (weak.TryGetTarget(out var target)) target.OnViewportMapped(); }, GtkPeers.Report), after: true);
        var cancel = new Native.Callbacks.Operation(
            (_, _) => { if (weak.TryGetTarget(out var target)) target.CancelRestore(); }, GtkPeers.Report);
        Native.Callbacks.ConnectSimple(Handle, "unmap", cancel, after: true);
        Native.Callbacks.ConnectSimple(Handle, "destroy", cancel, after: true);
    }

    void OnViewportMapped()
    {
        RestoreContentWindows();
        // Complete the entire subtree's map/reparent cycle before checking
        // again. GTK may hide the bin window later in the same signal stack.
        if (_restoreSource == 0)
            _restoreSource = Native.MainLoop.Idle(() =>
            {
                _restoreSource = 0;
                if (LiveHandle != IntPtr.Zero && Native.Abi.gtk_widget_get_mapped(Handle) != 0)
                {
                    RestoreContentWindows();
                    Native.Abi.gtk_widget_queue_draw(Handle);
                }
                return false;
            });
    }

    void CancelRestore()
    {
        if (_restoreSource == 0) return;
        Native.MainLoop.Remove(_restoreSource);
        _restoreSource = 0;
    }

    void RestoreContentWindows()
    {
        // Layout.ShowAll may realize/map this subtree before the shell mounts
        // it. Reparenting/unmapping hides the registered internal GdkWindows;
        // GTK's subsequent map can leave the bin window hidden even though
        // the viewport and all its children report IsMapped == true.
        // Restore only while mapped: never expose a hidden/unmounted viewport.
        if (Native.Abi.gtk_widget_get_mapped(Handle) == 0) return;
        Restore(Native.Abi.gtk_viewport_get_view_window(Handle));
        Restore(Native.Abi.gtk_viewport_get_bin_window(Handle));

        static void Restore(IntPtr window)
        {
            if (window != IntPtr.Zero && Native.Abi.gdk_window_is_visible(window) == 0)
                Native.Abi.gdk_window_show(window);
        }
    }

    private bool OnDrawn(IntPtr context)
    {
        // A windowless parent draws into another GdkWindow. Its pixels do not
        // automatically back this viewport's native surface after resize/remap.
        // Recreate the normal ancestor backdrop, then let GTK draw our own CSS
        // background and children. No hardcoded color or theme override is used.
        var ancestors = new Stack<IntPtr>();
        for (var parent = Native.Abi.gtk_widget_get_parent(Handle); parent != IntPtr.Zero; parent = Native.Abi.gtk_widget_get_parent(parent))
            ancestors.Push(parent);
        Native.Abi.cairo_save(context);
        try
        {
            Native.Abi.cairo_rectangle(context, 0, 0, Native.Abi.gtk_widget_get_allocated_width(Handle), Native.Abi.gtk_widget_get_allocated_height(Handle));
            Native.Abi.cairo_clip(context);
            Native.Abi.cairo_set_operator(context, 1); // CAIRO_OPERATOR_SOURCE
            Native.Abi.cairo_set_source_rgba(context, 0, 0, 0, 0);
            Native.Abi.cairo_paint(context);
            Native.Abi.cairo_set_operator(context, 2); // CAIRO_OPERATOR_OVER
            foreach (var ancestor in ancestors)
                if (Native.Gtk.Allocation.Translate(ancestor, Handle, 0, 0, out var x, out var y))
                    Native.Abi.gtk_render_background(Native.Abi.gtk_widget_get_style_context(ancestor), context, x, y, Native.Abi.gtk_widget_get_allocated_width(ancestor), Native.Abi.gtk_widget_get_allocated_height(ancestor));
        }
        finally { Native.Abi.cairo_restore(context); }
        return false; // Continue with GtkViewport drawing.
    }
}
