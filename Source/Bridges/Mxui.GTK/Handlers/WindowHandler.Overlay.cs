namespace MicroSugar.Mxui.GTK;

public partial class WindowHandler
{
    public IDisposable ShowOverlay(IView content, Rect clientBounds)
    {
        var owner = PlatformWindow ?? throw new InvalidOperationException("The owner has no native window.");
        var gdk = GtkPeers.Surface(owner);
        if (content is not IVirtualView { Handler.PlatformView.View: Native.Gtk.Widget child } || gdk == IntPtr.Zero ||
            !Gtk3PointerInterop.TryGetWindowOrigin(gdk, out var x, out var y))
            throw new NotSupportedException("This GDK backend does not expose overlay screen coordinates.");
        var overlay = new Native.Gtk.Window();
        try
        {
            var handle = overlay.Handle;
            Native.Abi.gtk_window_set_decorated(handle, 0);
            Native.Abi.gtk_window_set_resizable(handle, 0);
            Native.Abi.gtk_window_set_accept_focus(handle, 0);
            Native.Abi.gtk_window_set_focus_on_map(handle, 0);
            Native.Abi.gtk_window_set_skip_taskbar_hint(handle, 1);
            Native.Abi.gtk_window_set_skip_pager_hint(handle, 1);
            Native.Abi.gtk_window_set_keep_above(handle, 1);
            Native.Abi.gtk_window_set_transient_for(handle, owner.Handle);
            Native.Abi.gtk_window_set_type_hint(handle, (int)Native.Gdk.WindowTypeHint.Dnd);
            Native.Abi.gtk_window_set_default_size(handle, Dpi.ToPixel(clientBounds.Width, owner), Dpi.ToPixel(clientBounds.Height, owner));
            Native.Abi.gtk_window_move(handle, x + Dpi.ToPixel(clientBounds.X, owner), y + Dpi.ToPixel(clientBounds.Y, owner));
            Native.Abi.gtk_container_add(overlay.Handle, child.Handle); Native.Abi.gtk_widget_realize(overlay.Handle);
            var native = GtkPeers.Surface(overlay);
            if (native != IntPtr.Zero) { using var empty = new Native.Cairo.Region(); Native.Abi.gdk_window_input_shape_combine_region(native, empty.Handle, 0, 0); }
            content.Measure(clientBounds.Width, clientBounds.Height); content.Arrange(new Rect(0,0,clientBounds.Width,clientBounds.Height));
            Native.Abi.gtk_widget_show_all(overlay.Handle); content.OnLoaded();
            return new OverlayLease(overlay, child, content);
        }
        catch { Native.Abi.gtk_container_remove(overlay.Handle, child.Handle); overlay.Dispose(); throw; }
    }
    private sealed class OverlayLease(Native.Gtk.Window window, Native.Gtk.Widget child, IView content) : IDisposable
    {
        private Native.Gtk.Window? _window = window;
        public void Dispose()
        {
            var value = _window; _window = null;
            if (value is null) return;
            content.OnUnloaded(); Native.Abi.gtk_container_remove(value.Handle, child.Handle); Native.Abi.gtk_widget_hide(value.Handle); value.Dispose();
        }
    }
}

