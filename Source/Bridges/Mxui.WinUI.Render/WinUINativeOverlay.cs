using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinUI.Rendering;

/// <summary>Native overlay of a WinUI drawing surface: a hit-test-transparent Canvas above the
/// SwapChainPanel. Each slot is a clipped Canvas (visible part) holding an offset Canvas (full
/// bounds) that holds the mounted element. XAML units are logical DIPs, like Mxui geometry.
/// Disposing detaches mounted elements without destroying them.</summary>
internal sealed class WinUINativeOverlay : IRenderSurfaceNativeOverlayFeature, IDisposable
{
    private readonly Panel _root;
    private readonly Canvas _layer = new() { IsHitTestVisible = true };
    private readonly List<Slot> _slots = new();
    private bool _disposed;

    public WinUINativeOverlay(Panel root)
    {
        _root = root;
        // Null background: only mounted elements take input; the rest falls through to the surface.
        _root.Children.Add(_layer);
    }

    public INativeOverlaySlot CreateSlot()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(WinUINativeOverlay));
        var slot = new Slot(this);
        _slots.Add(slot);
        return slot;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var slot in _slots.ToArray()) slot.Dispose();
        _root.Children.Remove(_layer);
    }

    private sealed class Slot : INativeOverlaySlot
    {
        private readonly WinUINativeOverlay _owner;
        private readonly Canvas _clip = new() { Visibility = Visibility.Collapsed };
        private readonly Canvas _inner = new();
        private readonly RectangleGeometry _clipGeometry = new();
        private FrameworkElement? _view;
        private bool _fill, _disposed;

        public Slot(WinUINativeOverlay owner)
        {
            _owner = owner;
            _clip.Clip = _clipGeometry;
            _clip.Children.Add(_inner);
            owner._layer.Children.Add(_clip);
        }

        public bool Mount(object platformView, bool fill)
        {
            if (_disposed || platformView is not FrameworkElement element) return false;
            if (element.Parent is not null && !ReferenceEquals(element.Parent, _inner)) return false;
            Unmount();
            _view = element; _fill = fill;
            _inner.Children.Add(element);
            return true;
        }

        public void Unmount()
        {
            _clip.Visibility = Visibility.Collapsed;
            if (_view is not { } view) return;
            _view = null;
            _inner.Children.Remove(view);
        }

        public void Update(Rect bounds, Rect clip, bool visible)
        {
            if (_disposed) return;
            Canvas.SetLeft(_clip, clip.X); Canvas.SetTop(_clip, clip.Y);
            _clip.Width = Math.Max(0, clip.Width); _clip.Height = Math.Max(0, clip.Height);
            _clipGeometry.Rect = new Windows.Foundation.Rect(0, 0, Math.Max(0, clip.Width), Math.Max(0, clip.Height));
            Canvas.SetLeft(_inner, bounds.X - clip.X); Canvas.SetTop(_inner, bounds.Y - clip.Y);
            _inner.Width = Math.Max(0, bounds.Width); _inner.Height = Math.Max(0, bounds.Height);
            if (_fill && _view is { } view) { view.Width = _inner.Width; view.Height = _inner.Height; }
            var visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (_clip.Visibility != visibility) _clip.Visibility = visibility;
        }

        public void SetOrder(int order)
        {
            if (!_disposed) Canvas.SetZIndex(_clip, order);
        }

        public void Dispose()
        {
            if (_disposed) return;
            Unmount();
            _disposed = true;
            _owner._slots.Remove(this);
            _owner._layer.Children.Remove(_clip);
        }
    }
}
