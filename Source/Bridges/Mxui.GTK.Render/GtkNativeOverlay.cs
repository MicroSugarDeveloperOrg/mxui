using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK.Rendering;

/// <summary>Native overlay of a GTK3 drawing surface. The host wraps its drawing widget in a
/// Gtk.Overlay; each slot is an overlay child (own GdkWindow, which clips) placed by margins at the
/// visible rectangle, holding an inner Fixed at the full bounds. The inner Fixed is a registered
/// frame host, so hosted Mxui native views keep receiving their own SetFrame.
/// Disposing detaches mounted widgets without destroying them.</summary>
internal sealed class GtkNativeOverlay(Overlay outer, Func<IntPtr, bool>? scroll = null) : IRenderSurfaceNativeOverlayFeature, IDisposable
{
    private readonly Overlay _outer = outer;
    private readonly Func<IntPtr, bool>? _scroll = scroll;
    private readonly List<Slot> _slots = new();
    internal Action? SurfaceCovered { get; set; }
    internal bool HasVisibleSlots => _slots.Any(slot => slot.CoversSurface);
    private bool _disposed;

    public INativeOverlaySlot CreateSlot()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(GtkNativeOverlay));
        Native.GtkThread.Initialize();
        var slot = new Slot(this);
        _slots.Add(slot);
        return slot;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var slot in _slots.ToArray()) slot.Dispose();
    }

    private sealed class Slot : INativeOverlaySlot
    {
        private readonly GtkNativeOverlay _owner;
        private readonly Widget _clip;
        private readonly Native.Gdk.EventSignal _scrollSignal;
        private readonly Fixed _inner;
        private Widget? _view;
        private bool _fill, _disposed;

        public Slot(GtkNativeOverlay owner)
        {
            _owner = owner;
            // A windowed Fixed clips its children to the visible rectangle.
            var clip = Native.Gtk.ClipFixed.Create();
            var inner = new Native.Gtk.Fixed();
            _clip = clip;
            _inner = inner;
            Native.Gtk.WidgetLayout.AlignStart(_clip.Handle);
            Native.Abi.gtk_widget_set_no_show_all(_clip.Handle, 1);
            Native.Abi.gtk_widget_set_has_window(_clip.Handle, 1);
            Native.Abi.gtk_widget_add_events(_clip.Handle, (int)(Native.Gdk.EventMask.ScrollMask | Native.Gdk.EventMask.SmoothScrollMask));
            _scrollSignal = new Native.Gdk.EventSignal(_clip.Handle, "scroll-event", ForwardScroll);
            Native.Abi.gtk_fixed_put(_clip.Handle, _inner.Handle, 0, 0);
            Native.Abi.gtk_widget_show(_inner.Handle);
            Native.Abi.gtk_overlay_add_overlay(owner._outer.Handle, _clip.Handle);
        }

        private bool ForwardScroll(IntPtr ev) =>
            !_disposed && _view is not null && _owner._scroll?.Invoke(ev) == true;

        public bool Mount(object platformView, bool fill)
        {
            if (_disposed || platformView is not Widget widget) return false;
            var parent = Native.Abi.gtk_widget_get_parent(widget.Handle);
            if (parent != IntPtr.Zero && parent != _inner.Handle) return false;
            Unmount();
            _view = widget; _fill = fill;
            if (Native.Abi.gtk_widget_get_parent(widget.Handle) == IntPtr.Zero) Native.Abi.gtk_fixed_put(_inner.Handle, widget.Handle, 0, 0);
            Native.Abi.gtk_widget_show(widget.Handle);
            GtkFrameHosts.Register(_inner, new CanvasHost.FixedFrameHost(_inner));
            return true;
        }

        public void Unmount()
        {
            CoversSurface = false;
            Native.Abi.gtk_widget_hide(_clip.Handle);
            if (_view is not { } view) return;
            _view = null;
            GtkFrameHosts.Unregister(_inner);
            if (Native.Abi.gtk_widget_get_parent(view.Handle) == _inner.Handle) Native.Abi.gtk_container_remove(_inner.Handle, view.Handle);
        }

        internal bool CoversSurface { get; private set; }
        public void Update(Rect bounds, Rect clip, bool visible)
        {
            if (_disposed) return;
            var covered = visible && !clip.IsEmpty;
            if (covered && !CoversSurface) _owner.SurfaceCovered?.Invoke();
            CoversSurface = covered;
            // Round in surface coordinates before subtracting the clip origin.
            var factor = Dpi.FactorOf(_clip);
            var viewport = Layout.RoundFrame(clip, factor);
            var content = Layout.RoundFrame(bounds, factor);
            Native.Abi.gtk_widget_set_margin_start(_clip.Handle, viewport.X);
            Native.Abi.gtk_widget_set_margin_top(_clip.Handle, viewport.Y);
            Native.Abi.gtk_widget_set_size_request(_clip.Handle, viewport.Width, viewport.Height);
            Native.Abi.gtk_fixed_move(_clip.Handle, _inner.Handle, content.X - viewport.X, content.Y - viewport.Y);
            Native.Abi.gtk_widget_set_size_request(_inner.Handle, content.Width, content.Height);
            if (_fill && _view is { } view)
                Native.Abi.gtk_widget_set_size_request(view.Handle, content.Width, content.Height);
            if (visible != (Native.Abi.gtk_widget_get_visible(_clip.Handle) != 0)) Native.Abi.gtk_widget_set_visible(_clip.Handle, visible ? 1 : 0);
        }

        // Gtk.Overlay stacks overlay children in insertion order; slots keep their creation order.
        public void SetOrder(int order) { }

        public void Dispose()
        {
            if (_disposed) return;
            Unmount();
            _disposed = true;
            _owner._slots.Remove(this);
            if (Native.Abi.gtk_widget_get_parent(_clip.Handle) == _owner._outer.Handle)
                Native.Abi.gtk_container_remove(_owner._outer.Handle, _clip.Handle);
            _scrollSignal.Disconnect(_clip.Handle);
            Native.Abi.gtk_widget_destroy(_clip.Handle);
        }
    }
}
