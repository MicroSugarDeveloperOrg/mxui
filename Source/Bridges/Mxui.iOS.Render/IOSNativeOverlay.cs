using CoreGraphics;
using MicroSugar.Mxui.Rendering;
using UIKit;

namespace MicroSugar.Mxui.iOS.Rendering;

/// <summary>Native overlay of an iOS drawing surface: subviews of the surface view, added after any
/// GPU layer view so they stay above it. Each slot is a clipping UIView (visible part) holding an
/// inner UIView (full bounds); hosted Mxui native views keep their own frames inside it. UIKit points
/// are Mxui logical pixels. Mounted views are detached, never disposed, on unmount or disposal.</summary>
internal sealed class IOSNativeOverlay(UIView surface) : IRenderSurfaceNativeOverlayFeature, IDisposable
{
    private readonly UIView _surface = surface;
    private readonly List<Slot> _slots = new();
    private bool _disposed;

    public INativeOverlaySlot CreateSlot()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(IOSNativeOverlay));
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
        foreach (var slot in _slots.OrderBy(slot => slot.Order)) _surface.BringSubviewToFront(slot.Clip);
    }

    private sealed class Slot : INativeOverlaySlot
    {
        private readonly IOSNativeOverlay _owner;
        internal readonly UIView Clip = new() { ClipsToBounds = true, Hidden = true, BackgroundColor = UIColor.Clear };
        private readonly UIView _inner = new() { BackgroundColor = UIColor.Clear };
        private UIView? _view;
        private bool _fill, _disposed;
        internal int Order;

        public Slot(IOSNativeOverlay owner)
        {
            _owner = owner;
            Clip.AddSubview(_inner);
            owner._surface.AddSubview(Clip);
        }

        public bool Mount(object platformView, bool fill)
        {
            if (_disposed || platformView is not UIView view) return false;
            if (view.Superview is { } parent && !ReferenceEquals(parent, _inner)) return false;
            Unmount();
            _view = view; _fill = fill;
            if (view.Superview is null) _inner.AddSubview(view);
            return true;
        }

        public void Unmount()
        {
            Clip.Hidden = true;
            if (_view is not { } view) return;
            _view = null;
            if (ReferenceEquals(view.Superview, _inner)) view.RemoveFromSuperview();
        }

        public void Update(Rect bounds, Rect clip, bool visible)
        {
            if (_disposed) return;
            Clip.Frame = new CGRect(clip.X, clip.Y, Math.Max(0, clip.Width), Math.Max(0, clip.Height));
            _inner.Frame = new CGRect(bounds.X - clip.X, bounds.Y - clip.Y, Math.Max(0, bounds.Width), Math.Max(0, bounds.Height));
            if (_fill && _view is { } view) view.Frame = new CGRect(0, 0, _inner.Frame.Width, _inner.Frame.Height);
            Clip.Hidden = !visible;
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
            Clip.RemoveFromSuperview();
            _inner.Dispose(); Clip.Dispose();
        }
    }
}
