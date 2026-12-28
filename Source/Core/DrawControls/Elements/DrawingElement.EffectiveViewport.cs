namespace MicroSugar.Mxui.DrawControls;

/// <summary>The part of the scene an element can show, in its own coordinates (standard EffectiveViewportChanged).</summary>
public sealed class EffectiveViewportChangedEventArgs(Rect effectiveViewport) : EventArgs
{
    /// <summary>The scene bounds clipped by every enclosing scroll viewer; it may extend beyond the element.
    /// Empty when the element is detached or hidden.</summary>
    public Rect EffectiveViewport { get; } = effectiveViewport;
}

// Subscribers register with the scene they are in and move with ancestry changes, so a scene never
// keeps a removed element alive. The scene recomputes after layout, before input and before each frame.
public abstract partial class DrawingElement
{
    private EventHandler<EffectiveViewportChangedEventArgs>? _effectiveViewportChanged;
    private DrawingScene? _viewportScene;
    private Rect? _effectiveViewport;
    public event EventHandler<EffectiveViewportChangedEventArgs>? EffectiveViewportChanged
    {
        add
        {
            var first = _effectiveViewportChanged is null;
            _effectiveViewportChanged += value;
            if (first && _effectiveViewportChanged is not null) { AncestryChanged += ViewportAncestryChanged; RegisterViewport(); }
        }
        remove
        {
            _effectiveViewportChanged -= value;
            if (_effectiveViewportChanged is null) { AncestryChanged -= ViewportAncestryChanged; _viewportScene?.UnregisterViewport(this); _viewportScene = null; _effectiveViewport = null; }
        }
    }
    private void ViewportAncestryChanged(object? sender, EventArgs e) => RegisterViewport();
    private void RegisterViewport()
    {
        var scene = IsDisposed ? null : VisualRoot as DrawingScene;
        if (ReferenceEquals(scene, _viewportScene)) return;
        _viewportScene?.UnregisterViewport(this);
        _viewportScene = scene; _effectiveViewport = null;
        scene?.RegisterViewport(this);
    }
    /// <summary>Recomputes the effective viewport and raises the event when it changed.</summary>
    internal void RefreshEffectiveViewport()
    {
        if (_effectiveViewportChanged is null) return;
        var viewport = default(Rect);
        if (!IsDisposed && DrawingTextSelectionGeometry.ToRoot(this, out var root, out var matrix) && root is not null)
        {
            var visible = new Rect(0, 0, root.LayoutRect.Width, root.LayoutRect.Height);
            for (var node = VisualParent; node is not null && !ReferenceEquals(node, root) && visible.Width > 0 && visible.Height > 0; node = node.VisualParent)
                if (node is IDrawingContentScrollViewer && DrawingTextSelectionGeometry.ToRoot(node, out _, out var clip))
                    visible = Intersect(visible, DrawingTextSelectionGeometry.MapBounds(clip, new Rect(0, 0, node.LayoutRect.Width, node.LayoutRect.Height)));
            if (visible.Width > 0 && visible.Height > 0) viewport = DrawingTextSelectionGeometry.MapBounds(matrix.Inverse(), visible);
        }
        if (_effectiveViewport == viewport) return;
        _effectiveViewport = viewport;
        _effectiveViewportChanged?.Invoke(this, new EffectiveViewportChangedEventArgs(viewport));
    }
    private static Rect Intersect(Rect a, Rect b)
    {
        var left = Math.Max(a.Left, b.Left); var top = Math.Max(a.Top, b.Top);
        var right = Math.Min(a.Right, b.Right); var bottom = Math.Min(a.Bottom, b.Bottom);
        return right > left && bottom > top ? new Rect(left, top, right - left, bottom - top) : default;
    }
}

public sealed partial class DrawingScene
{
    private List<DrawingElement>? _viewportListeners;
    internal void RegisterViewport(DrawingElement element) { (_viewportListeners ??= new()).Add(element); InvalidateVisual(); }
    internal void UnregisterViewport(DrawingElement element) => _viewportListeners?.Remove(element);
    private void RefreshEffectiveViewports()
    {
        if (_viewportListeners is not { Count: > 0 } listeners) return;
        foreach (var element in listeners.ToArray()) element.RefreshEffectiveViewport();
    }
}
