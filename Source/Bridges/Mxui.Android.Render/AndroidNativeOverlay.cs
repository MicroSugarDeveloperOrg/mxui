using Android.Views;
using Android.Widget;
using MicroSugar.Mxui.Android;
using MicroSugar.Mxui.Rendering;
using AView = Android.Views.View;

namespace MicroSugar.Mxui.Android.Rendering;

/// <summary>Native overlay of an Android drawing surface. The host wraps its SurfaceView in a
/// FrameLayout; each slot is a clipping FrameLayout added after the surface (so it draws above it and
/// takes touch input), holding an inner FrameLayout at the full bounds. Positioning uses margins, like
/// MxuiPlatformCommands.ApplyFrame, so hosted Mxui native views keep their own frames inside the inner
/// layout. Mounted views are detached, never disposed, on unmount or disposal.</summary>
internal sealed class AndroidNativeOverlay(FrameLayout container) : IRenderSurfaceNativeOverlayFeature, IDisposable
{
    private readonly FrameLayout _container = container;
    private readonly List<Slot> _slots = new();
    private bool _disposed;

    public INativeOverlaySlot CreateSlot()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(AndroidNativeOverlay));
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
        foreach (var slot in _slots.OrderBy(slot => slot.Order)) _container.BringChildToFront(slot.Clip);
    }

    private sealed class Slot : INativeOverlaySlot
    {
        private readonly AndroidNativeOverlay _owner;
        internal readonly FrameLayout Clip;
        private readonly FrameLayout _inner;
        private AView? _view;
        private bool _fill, _disposed;
        internal int Order;

        public Slot(AndroidNativeOverlay owner)
        {
            _owner = owner;
            var context = owner._container.Context!;
            Clip = new FrameLayout(context) { Visibility = ViewStates.Gone };
            Clip.SetClipChildren(true); Clip.SetClipToPadding(true);
            _inner = new FrameLayout(context);
            Clip.AddView(_inner, new FrameLayout.LayoutParams(0, 0));
            owner._container.AddView(Clip, new FrameLayout.LayoutParams(0, 0));
        }

        public bool Mount(object platformView, bool fill)
        {
            if (_disposed || platformView is not AView view) return false;
            if (view.Parent is { } parent && !ReferenceEquals(parent, _inner)) return false;
            Unmount();
            _view = view; _fill = fill;
            if (view.Parent is null)
            {
                if (fill) _inner.AddView(view, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
                else _inner.AddView(view); // keeps the LayoutParameters its Mxui handler assigned
            }
            return true;
        }

        public void Unmount()
        {
            Clip.Visibility = ViewStates.Gone;
            if (_view is not { } view) return;
            _view = null;
            if (ReferenceEquals(view.Parent, _inner)) _inner.RemoveView(view);
        }

        public void Update(Rect bounds, Rect clip, bool visible)
        {
            if (_disposed) return;
            var density = Dpi.Of(_owner._container);
            var (clipLeft, clipTop, clipWidth, clipHeight) = Dpi.ToPx(clip, density);
            var (left, top, width, height) = Dpi.ToPx(bounds, density);
            // New LayoutParams each time: setLayoutParams always requests layout (see ApplyFrame).
            Clip.LayoutParameters = new FrameLayout.LayoutParams(Math.Max(0, clipWidth), Math.Max(0, clipHeight)) { LeftMargin = clipLeft, TopMargin = clipTop };
            _inner.LayoutParameters = new FrameLayout.LayoutParams(Math.Max(0, width), Math.Max(0, height)) { LeftMargin = left - clipLeft, TopMargin = top - clipTop };
            var state = visible ? ViewStates.Visible : ViewStates.Gone;
            if (Clip.Visibility != state) Clip.Visibility = state;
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
            if (ReferenceEquals(Clip.Parent, _owner._container)) _owner._container.RemoveView(Clip);
            Clip.RemoveView(_inner);
            _inner.Dispose(); Clip.Dispose();
        }
    }
}
