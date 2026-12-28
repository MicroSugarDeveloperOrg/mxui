using AppKit;
using CoreGraphics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.macOS.Rendering;

/// <summary>Native overlay of a macOS drawing surface: subviews of the (flipped) surface view, added
/// after any GPU layer view so they stay above it. Each slot is a layer-clipped flipped NSView (visible
/// part) holding a flipped inner NSView (full bounds); hosted Mxui native views keep their own frames,
/// which assume flipped parents like MxuiContainerView. AppKit points are Mxui logical pixels.
/// Mounted views are detached, never disposed, on unmount or disposal.</summary>
internal sealed class MacOSNativeOverlay(NSView surface) : IRenderSurfaceNativeOverlayFeature, IDisposable
{
    private readonly NSView _surface = surface;
    private readonly List<Slot> _slots = new();
    private bool _disposed;

    public INativeOverlaySlot CreateSlot()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(MacOSNativeOverlay));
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
        foreach (var slot in _slots.OrderBy(slot => slot.Order))
            _surface.AddSubview(slot.Clip, NSWindowOrderingMode.Above, null);
    }

    private sealed class FlippedView : NSView
    {
        public FlippedView() : base(CGRect.Empty) { }
        public override bool IsFlipped => true;
    }

    private sealed class Slot : INativeOverlaySlot
    {
        private readonly MacOSNativeOverlay _owner;
        internal readonly NSView Clip = new FlippedView { Hidden = true, WantsLayer = true };
        private readonly NSView _inner = new FlippedView();
        private NSView? _view;
        private bool _fill, _disposed;
        internal int Order;

        public Slot(MacOSNativeOverlay owner)
        {
            _owner = owner;
            if (Clip.Layer is { } layer) layer.MasksToBounds = true;
            Clip.AddSubview(_inner);
            owner._surface.AddSubview(Clip);
        }

        public bool Mount(object platformView, bool fill)
        {
            if (_disposed || platformView is not NSView view) return false;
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
