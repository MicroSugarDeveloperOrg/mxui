using Gtk;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK4.Rendering;

/// <summary>Native overlay of a GTK4 drawing surface. Each slot is an overlay child of the surface's
/// Gtk.Overlay: a clipping Fixed placed by margins at the visible rectangle, holding an inner Fixed at
/// the full bounds. The inner Fixed is a registered frame host, so a hosted Mxui native view keeps
/// receiving its own SetFrame. A slot only covers its own rectangle, so the rest of the surface keeps
/// pointer input. Disposing detaches mounted widgets without destroying them.</summary>
internal sealed class Gtk4NativeOverlay(Overlay outer, Func<EventControllerScroll, double, double, Point?, bool>? scroll = null) : IRenderSurfaceNativeOverlayFeature, IDisposable
{
    private readonly Overlay _outer = outer;
    private readonly Func<EventControllerScroll, double, double, Point?, bool>? _scroll = scroll;
    private readonly List<Slot> _slots = new();
    internal Action? SurfaceCovered { get; set; }
    internal bool HasVisibleSlots => _slots.Any(slot => slot.CoversSurface);
    private bool _disposed;

    public INativeOverlaySlot CreateSlot()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(Gtk4NativeOverlay));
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

    private sealed class InnerFrameHost(Fixed inner) : IGtkFrameHost
    {
        void IGtkFrameHost<Widget>.SetChildFrame(Widget child, Rect frame)
        {
            if (child.GetParent() != inner) return;
            // Fixed allocates from the child's native request. Mxui Layout deliberately
            // measures as 1x1; forwarding only position leaves native panels invisible.
            child.SetSizeRequest(Dpi.ToGtkSize(frame.Width, child, minimum: 0),
                Dpi.ToGtkSize(frame.Height, child, minimum: 0));
            inner.Move(child, Dpi.ToGtk(frame.X, child), Dpi.ToGtk(frame.Y, child));
        }
    }

    private sealed class Slot : INativeOverlaySlot
    {
        private readonly Gtk4NativeOverlay _owner;
        private readonly Fixed _clip = Fixed.New();
        private readonly Fixed _inner = Fixed.New();
        private readonly EventControllerMotion _motion = EventControllerMotion.New();
        private readonly Gtk4PointerPosition _position = new();
        private readonly Gtk4OwnedSignals _signals = new();
        private readonly GObject.SignalHandler<EventControllerMotion, EventControllerMotion.EnterSignalArgs> _enter;
        private readonly GObject.SignalHandler<EventControllerMotion, EventControllerMotion.MotionSignalArgs> _move;
        private readonly GObject.SignalHandler<EventControllerMotion> _leave;
        private readonly GObject.ReturningSignalHandler<EventControllerScroll, EventControllerScroll.ScrollSignalArgs, bool> _forwardScroll;
        private readonly EventControllerScroll _scroll = EventControllerScroll.New(EventControllerScrollFlags.BothAxes);
        private Widget? _view;
        private bool _fill, _disposed;

        public Slot(Gtk4NativeOverlay owner)
        {
            _owner = owner;
            _enter = _signals.Weak<EventControllerMotion, EventControllerMotion.EnterSignalArgs>(TrackEnter);
            _move = _signals.Weak<EventControllerMotion, EventControllerMotion.MotionSignalArgs>(TrackMotion);
            _leave = _signals.Weak<EventControllerMotion>(ClearPosition);
            _motion.OnEnter += _enter; _motion.OnMotion += _move; _motion.OnLeave += _leave;
            _clip.AddController(_motion);
            _scroll.SetPropagationPhase(PropagationPhase.Bubble);
            _forwardScroll = _signals.Weak<EventControllerScroll, EventControllerScroll.ScrollSignalArgs, bool>(ForwardScroll);
            _scroll.OnScroll += _forwardScroll;
            _clip.AddController(_scroll);
            _clip.SetOverflow(Overflow.Hidden);
            _clip.SetHalign(Align.Start); _clip.SetValign(Align.Start);
            _clip.Put(_inner, 0, 0);
            _clip.SetVisible(false);
            GtkFrameHosts.Register(_inner, new InnerFrameHost(_inner));
            owner._outer.AddOverlay(_clip);
        }

        private void TrackEnter(EventControllerMotion _, EventControllerMotion.EnterSignalArgs args) => _position.Track(args.X, args.Y);
        private void TrackMotion(EventControllerMotion _, EventControllerMotion.MotionSignalArgs args) => _position.Track(args.X, args.Y);
        private void ClearPosition(EventControllerMotion _, EventArgs args) => _position.Clear();

        private bool ForwardScroll(EventControllerScroll controller, EventControllerScroll.ScrollSignalArgs args)
            => !_disposed && _view is not null && (_owner._scroll?.Invoke(controller, args.Dx, args.Dy, _position.Get(_clip.GetWidth(), _clip.GetHeight())) ?? false);

        public bool Mount(object platformView, bool fill)
        {
            if (_disposed || platformView is not Widget widget) return false;
            if (widget.GetParent() is { } parent && parent != _inner) return false;
            Unmount();
            _view = widget; _fill = fill;
            if (widget.GetParent() is null) _inner.Put(widget, 0, 0);
            return true;
        }

        public void Unmount()
        {
            CoversSurface = false;
            _position.Clear();
            _clip.SetVisible(false);
            if (_view is not { } view) return;
            _view = null;
            if (view.GetParent() == _inner) { Gtk4RetiredWidgets.Retire(view); _inner.Remove(view); }
        }

        internal bool CoversSurface { get; private set; }
        public void Update(Rect bounds, Rect clip, bool visible)
        {
            if (_disposed) return;
            var covered = visible && !clip.IsEmpty;
            if (covered && !CoversSurface) _owner.SurfaceCovered?.Invoke();
            CoversSurface = covered;
            // Sync can run inside the DrawingArea snapshot. Changing Fixed allocation
            // here invalidates a sibling which GTK is about to snapshot in this pass.
            Gtk4NativeDrawingPhase.Run(() => ApplyGeometry(bounds, clip, visible));
        }

        private void ApplyGeometry(Rect bounds, Rect clip, bool visible)
        {
            if (_disposed) return;
            int Position(double dip) => (int)Math.Round(Dpi.ToGtk(dip, _clip));
            _clip.SetMarginStart(Math.Max(0, Position(clip.X)));
            _clip.SetMarginTop(Math.Max(0, Position(clip.Y)));
            _clip.SetSizeRequest(Dpi.ToGtkSize(clip.Width, _clip, minimum: 0), Dpi.ToGtkSize(clip.Height, _clip, minimum: 0));
            _clip.Move(_inner, Dpi.ToGtk(bounds.X - clip.X, _clip), Dpi.ToGtk(bounds.Y - clip.Y, _clip));
            var width = Dpi.ToGtkSize(bounds.Width, _inner, minimum: 0); var height = Dpi.ToGtkSize(bounds.Height, _inner, minimum: 0);
            _inner.SetSizeRequest(width, height);
            if (_fill && _view is { } view) view.SetSizeRequest(width, height);
            if (_clip.GetVisible() != visible) _clip.SetVisible(visible);
        }

        // Gtk.Overlay stacks overlay children in insertion order; slots keep their creation order.
        public void SetOrder(int order) { }

        public void Dispose()
        {
            if (_disposed) return;
            Unmount();
            _disposed = true;
            _owner._slots.Remove(this);
            _motion.OnEnter -= _enter; _motion.OnMotion -= _move; _motion.OnLeave -= _leave;
            _clip.RemoveController(_motion); _motion.Dispose();
            _scroll.OnScroll -= _forwardScroll;
            _clip.RemoveController(_scroll);
            _scroll.Dispose();
            GtkFrameHosts.Unregister(_inner);
            Gtk4RetiredWidgets.Retire(_clip);
            if (_clip.GetParent() == _owner._outer) _owner._outer.RemoveOverlay(_clip);
        }
    }
}
