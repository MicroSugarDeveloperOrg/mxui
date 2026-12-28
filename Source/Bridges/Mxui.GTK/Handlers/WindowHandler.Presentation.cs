using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.Native.Gtk.Window>>;

namespace MicroSugar.Mxui.GTK;

public partial class WindowHandler
{
    private bool _clientTitleBar;
    private Native.Gtk.Overlay? _titleOverlay;
    private Native.Gtk.Box? _titleBarSlot;
    private bool _syncingTitleOverlay;
    private WindowFullScreenTransition? _fullScreenTransition;
    static void MapFullScreen(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler || GetWindow(h) is not { } window) return;
        if (Native.Abi.gtk_widget_get_mapped(window.Handle) == 0) return;
        handler._fullScreenTransition ??= new(v, MxuiApplication.SharedApplication.Dispatcher,
            () => (((Native.Gdk.WindowState)Native.Gtk.WindowMetrics.State(window.Handle)) & Native.Gdk.WindowState.Fullscreen) != 0,
            target => { if (target) Native.Abi.gtk_window_fullscreen(window.Handle); else Native.Abi.gtk_window_unfullscreen(window.Handle); });
        handler._fullScreenTransition.Request();
        handler.RefreshTitleBarGeometry();
    }
    private void FullScreenChanged(bool full, IWindow model)
    {
        if (_fullScreenTransition is { } transition) transition.Observe(full);
        else if (!model.IsFullScreen && full) { model.IsFullScreen = full; MapFullScreen(this, model); }
    }
    static void MapTitleBarLayoutMode(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler || GetWindow(h) is not { } window) return;
        handler.SyncTitleBarOverlay(window, v);
        handler.RefreshTitleBarGeometry();
    }
    // Removing a mapped body unrealizes its drawing surface and stops active animations.
    // Keep the same main child throughout title changes and move only the header.
    private Native.Gtk.Overlay ContentOverlay(Native.Gtk.Window window)
    {
        if (_titleOverlay is { } existing) return existing;
        var overlay = _titleOverlay = new Native.Gtk.Overlay();
        Native.Abi.gtk_container_add(window.Handle, overlay.Handle);
        Native.Abi.gtk_widget_show(overlay.Handle);
        return overlay;
    }

    private void SyncTitleBarOverlay(Native.Gtk.Window window, IWindow model)
    {
        if (_syncingTitleOverlay || _headerBar is not { } bar || (_menuBox ?? (Native.Gtk.Widget?)_contentHost) is not { } body) return;
        _syncingTitleOverlay = true;
        try
        {
            var visible = WindowTitleBarPolicy.IsVisible(model) && (model.TitleBarContent is not null ||
                WindowTitleBarPolicy.Visibility(model) == WindowTitleBarVisibility.Visible || model.WindowStyle != WindowStyle.None);
            var overlayMode = _clientTitleBar || model.TitleBarContent is not null && model.TitleBarLayoutMode == WindowTitleBarLayoutMode.Overlay;
            var overlay = ContentOverlay(window);
            var inOverlay = Native.Abi.gtk_widget_get_parent(bar.Handle) == overlay.Handle;
            if (overlayMode != inOverlay)
            {
                GtkPeers.RemoveFromParent(bar);
                Native.Abi.gtk_widget_set_valign(bar.Handle, (int)(overlayMode ? Native.Gtk.Align.Start : Native.Gtk.Align.Fill));
                if (overlayMode)
                {
                    Native.Abi.gtk_widget_set_halign(bar.Handle, (int)Native.Gtk.Align.Fill);
                    overlay.AddOverlay(bar.Handle);
                    bar.ShowAll();
                }
                else if (_titleBarSlot is { } parentSlot)
                    Native.Abi.gtk_box_pack_start(parentSlot.Handle, bar.Handle, 1, 1, 0);
            }
            if (_titleBarSlot is { } slot) Native.Gtk.WidgetLayout.SetVisible(slot.Handle, !overlayMode && visible);
            Native.Gtk.WidgetLayout.SetVisible(bar.Handle, visible);
            // The requested height applies to custom content only; the native header keeps its own height.
            var requested = model.TitleBarContent is null ? 0 : model.RequestedTitleBarHeight;
            var margin = _clientTitleBar && visible && model.TitleBarLayoutMode == WindowTitleBarLayoutMode.Separate
                ? Math.Max(Native.Abi.gtk_widget_get_allocated_height(bar.Handle), Dpi.ToPixel(Math.Max(32, requested), bar)) : 0;
            if (Native.Abi.gtk_widget_get_margin_top(body.Handle) != margin)
            {
                Native.Abi.gtk_widget_set_margin_top(body.Handle, margin);
                // The header reports its height while GTK allocates the window, after the body.
                QueueContentResize();
            }
            if (_clientTitleBar) { Native.Abi.gtk_window_set_decorated(window.Handle, 0); SyncClientSize(model, window); }
        }
        finally { _syncingTitleOverlay = false; }
    }
    private void ReleaseTitleBarOverlay(Native.Gtk.Window window)
    {
        if (_titleOverlay is not { } overlay) return;
        _titleOverlay = null;
        if (window.LiveHandle == IntPtr.Zero) { overlay.Dispose(); return; }
        if (_headerBar is { } bar) overlay.RemoveIfParent(bar.Handle);
        if ((_menuBox ?? (Native.Gtk.Widget?)_contentHost) is { } body) overlay.RemoveIfParent(body.Handle);
        if (Native.Abi.gtk_bin_get_child(window.Handle) == overlay.Handle) Native.Abi.gtk_container_remove(window.Handle, overlay.Handle);
        Native.Abi.gtk_widget_destroy(overlay.Handle);
        overlay.Dispose();
    }
}
