using System.Windows.Forms;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinForms.Rendering;

/// <summary>Native overlay of a WinForms drawing surface: each slot is a clip Panel (visible part)
/// holding an offset Panel (full bounds) that holds the mounted Control. Child HWNDs are always
/// above the surface (airspace rule N-1). Disposing the overlay detaches mounted views without
/// disposing them, so hosted content can be mounted again.</summary>
internal sealed class WinFormsNativeOverlay(Control surface) : IRenderSurfaceNativeOverlayFeature, IDisposable
{
    private readonly Control _surface = surface;
    private readonly List<Slot> _slots = new();
    private bool _disposed;

    public INativeOverlaySlot CreateSlot()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(WinFormsNativeOverlay));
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

    private void Reorder()
    {
        // WinForms z-order: the control brought to front last is on top.
        foreach (var slot in _slots.OrderBy(slot => slot.Order)) slot.Clip.BringToFront();
    }

    private sealed class SlotPanel : Panel
    {
        public SlotPanel() { SetStyle(ControlStyles.SupportsTransparentBackColor, true); TabStop = false; }
    }

    private sealed class Slot : INativeOverlaySlot
    {
        private readonly WinFormsNativeOverlay _owner;
        internal readonly Panel Clip = new SlotPanel { Visible = false, Margin = Padding.Empty };
        private readonly Panel _inner = new SlotPanel { Margin = Padding.Empty };
        private Control? _view;
        private bool _fill, _disposed;
        internal int Order;

        public Slot(WinFormsNativeOverlay owner)
        {
            _owner = owner;
            Clip.Controls.Add(_inner);
            owner._surface.Controls.Add(Clip);
        }

        public bool Mount(object platformView, bool fill)
        {
            if (_disposed || platformView is not Control control) return false;
            if (control.Parent is not null && !ReferenceEquals(control.Parent, _inner)) return false;
            Unmount();
            _view = control; _fill = fill;
            if (fill) control.Dock = DockStyle.Fill;
            _inner.Controls.Add(control);
            return true;
        }

        public void Unmount()
        {
            Clip.Visible = false;
            if (_view is not { } view) return;
            _view = null;
            if (ReferenceEquals(view.Parent, _inner)) _inner.Controls.Remove(view);
            if (_fill) view.Dock = DockStyle.None;
        }

        public void Update(Rect bounds, Rect clip, bool visible)
        {
            if (_disposed) return;
            var surface = _owner._surface;
            int Device(double logical) => Dpi.ToDevice(surface, logical);
            var clipX = Device(clip.X); var clipY = Device(clip.Y);
            Clip.SetBounds(clipX, clipY, Math.Max(0, Device(clip.Width)), Math.Max(0, Device(clip.Height)));
            _inner.SetBounds(Device(bounds.X) - clipX, Device(bounds.Y) - clipY, Math.Max(0, Device(bounds.Width)), Math.Max(0, Device(bounds.Height)));
            if (Clip.Visible != visible) Clip.Visible = visible;
        }

        public void SetOrder(int order)
        {
            if (_disposed || Order == order) return;
            Order = order; _owner.Reorder();
        }

        public void Dispose()
        {
            if (_disposed) return;
            Unmount();
            _disposed = true;
            _owner._slots.Remove(this);
            Clip.Parent?.Controls.Remove(Clip);
            // The mounted view was detached above: disposing the panels never disposes hosted content.
            Clip.Dispose();
        }
    }
}
