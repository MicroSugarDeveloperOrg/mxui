using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

/// <summary>Native overlay of a HarmonyOS drawing surface. The host wraps its XComponent in a Stack; each
/// slot is a clipping Stack above the surface (visible part) holding an inner Stack (full bounds), so hosted
/// Mxui views keep their own frames. Mounted nodes are detached, never disposed, on unmount or disposal.</summary>
internal sealed class OhosNativeOverlay(OhosArkUINode container) : IRenderSurfaceNativeOverlayFeature, IDisposable
{
    private readonly List<Slot> _slots = new();
    private bool _disposed;

    public INativeOverlaySlot CreateSlot()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var slot = new Slot(this, container);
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
        private readonly OhosNativeOverlay _owner;
        private readonly OhosArkUINode _container;
        private readonly OhosArkUINode _clip = new(OhosArkUINodeType.Stack);
        private readonly OhosArkUINode _inner = new(OhosArkUINodeType.Stack);
        private OhosArkUINode? _view;
        private bool _fill, _disposed;

        internal Slot(OhosNativeOverlay owner, OhosArkUINode container)
        {
            _owner = owner;
            _container = container;
            _clip.SetClipToBounds(true);
            _clip.SetVisible(false);
            _clip.AddChild(_inner);
            container.AddChild(_clip);
        }

        public bool Mount(object platformView, bool fill)
        {
            if (_disposed || platformView is not OhosArkUINode { IsDisposed: false } view ||
                view.Parent is { } parent && !ReferenceEquals(parent, _inner)) return false;
            if (!ReferenceEquals(view, _view)) Unmount();
            _view = view;
            _fill = fill;
            if (view.Parent is null) _inner.AddChild(view);
            return true;
        }

        public void Unmount()
        {
            _clip.SetVisible(false);
            if (_view is not { } view) return;
            _view = null;
            _inner.RemoveChild(view);
        }

        public void Update(Rect bounds, Rect clip, bool visible)
        {
            if (_disposed) return;
            double density = MxuiPlatformCommands.ResolveWindow(_container)?.Density is > 0 and var value ? value : 1;
            int Px(double logical) => (int)Math.Round(logical * density);
            int clipLeft = Px(clip.X), clipTop = Px(clip.Y), width = Px(bounds.Width), height = Px(bounds.Height);
            _clip.SetFrame(clip, clipLeft, clipTop, Px(clip.Width), Px(clip.Height));
            _inner.SetFrame(bounds, Px(bounds.X) - clipLeft, Px(bounds.Y) - clipTop, width, height);
            if (_fill) _view?.SetFrame(new Rect(0, 0, bounds.Width, bounds.Height), 0, 0, width, height);
            _clip.SetVisible(visible);
        }

        // The surface keeps the default order, below every slot.
        public void SetOrder(int order)
        {
            if (!_disposed) _clip.SetZIndex(Math.Max(0, order) + 1);
        }

        public void Dispose()
        {
            if (_disposed) return;
            Unmount();
            _disposed = true;
            _owner._slots.Remove(this);
            _clip.Dispose();
            _inner.Dispose();
        }
    }
}
