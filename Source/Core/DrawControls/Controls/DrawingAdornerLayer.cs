using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Overlay layout, without changing the adorned element's parents, size or lifetime.</summary>
public partial class DrawingAdornerLayer : DrawingPanel, IDrawingAdornerLayer
{
    private readonly Dictionary<IDrawingAdorner, Slot> _slots = new();
    private readonly Dictionary<Slot, (Rect Clip, DrawingTransform ToRoot)> _clips = new();
    private KeyValuePair<IDrawingAdorner, Slot>[]? _snapshot;
    /// <summary>Positions one adorner over its target. It presents the adorner visually and owns it logically only when
    /// nobody else does: an adorner declared on an element stays that element's logical child, so DataContext and
    /// resources flow from the element it decorates.</summary>
    private sealed class Slot : DrawingContentPresenter
    {
        private IDrawingElement? _owned;
        public Slot() : base(false) => ClipToBounds = false;
        internal override bool IsBorrowed(IDrawingElement element) => false;
        protected override bool DrawOwnBackground => false;
        public void Show(IDrawingElement adorner)
        {
            if (adorner.LogicalParent is null) { LogicalOnlyChildren.Add(adorner); _owned = adorner; }
            try { Present(adorner); }
            catch { Release(); throw; }
        }
        public void Release()
        {
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run(() => Present(null));
            if (_owned is { } owned) { _owned = null; cleanup.Run(() => LogicalOnlyChildren.Remove(owned)); }
            cleanup.ThrowIfAny();
        }
    }
    private bool _refreshing;
    private IDisposable? _layoutRegistration;
    public DrawingAdornerLayer() { ClipToBounds = true; }
    protected override bool DrawOwnBackground => false;
    /// <summary>The nearest DrawingAdornerDecorator's layer, otherwise the scene's layer when it already exists.</summary>
    public static DrawingAdornerLayer? GetAdornerLayer(IDrawingElement element) => Resolve(element, create: false);
    /// <summary>Elements without a decorator use the scene's layer (created on first use), above content and below
    /// popups. Content in the popup layer (or in this layer) has no scene layer beneath it to use.</summary>
    internal static DrawingAdornerLayer? Resolve(IDrawingElement element, bool create)
    {
        var top = element;
        for (var parent = element.VisualParent; parent is not null; top = parent, parent = parent.VisualParent)
        {
            if (parent is DrawingAdornerDecorator decorator) return decorator.AdornerLayer;
            if (parent is DrawingScene scene)
                return top is IDrawingVisualState { ZIndex: >= DrawingScene.AdornerLayerZIndex } ? null
                    : create ? scene.GetOrCreateAdornerLayer() : scene.ExistingAdornerLayer;
        }
        return null;
    }
    public void Add(IDrawingAdorner adorner)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingAdornerLayer));
        if (adorner is null) throw new ArgumentNullException(nameof(adorner));
        if (_slots.ContainsKey(adorner)) return;
        if (adorner.IsDisposed || adorner.VisualParent is not null) throw new ArgumentException("The adorner is disposed or already shown elsewhere.", nameof(adorner));
        var slot = new Slot();
        try { slot.Show(adorner); Children.Add(slot); _slots.Add(adorner, slot); _snapshot = null; adorner.Disposed += AdornerDisposed; }
        catch { slot.Release(); slot.Dispose(); throw; }
        InvalidateVisual();
    }
    public bool Remove(IDrawingAdorner adorner)
    {
        if (!_slots.TryGetValue(adorner, out var slot)) return false;
        _slots.Remove(adorner); _clips.Remove(slot); _snapshot = null; adorner.Disposed -= AdornerDisposed;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => Children.Remove(slot)); cleanup.Run(slot.Release); cleanup.Run(slot.Dispose); cleanup.ThrowIfAny(); return true;
    }
    public IReadOnlyList<IDrawingAdorner> GetAdorners(IDrawingElement element)
        => _slots.Keys.Where(a => ReferenceEquals(a.AdornedElement, element)).ToArray();
    private void AdornerDisposed(object? sender, EventArgs e) { if (sender is IDrawingAdorner a) Remove(a); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    {
        var previous = _layoutRegistration; _layoutRegistration = null; previous?.Dispose();
        if (!IsDisposed && e.NewRoot is IDrawingPostLayoutHost host)
            _layoutRegistration = host.RegisterPostLayout(this, Refresh);
        base.OnVisualRootChanged(e);
    }
    protected override Size MeasureOverride(Size constraint) => Size.Zero;
    protected override void ArrangeOverride(Size size) => Refresh();
    internal void Refresh()
    {
        if (_refreshing || IsDisposed) return;
        _refreshing = true;
        try
        {
            // One snapshot per membership change (a callback may add or remove adorners) and one layer matrix per pass.
            var slots = _snapshot ??= _slots.ToArray();
            var layerValid = TryToRoot(this, out var layerMatrix);
            var fromRoot = layerValid ? layerMatrix.Inverse() : DrawingTransform.Identity;
            foreach (var pair in slots)
            {
                var target = pair.Key.AdornedElement; var slot = pair.Value;
                if (!_slots.ContainsKey(pair.Key)) continue;
                // Re-evaluate transforms even when Measure/Arrange are cached (e.g. an animation).
                var targetMatrix = DrawingTransform.Identity;
                var valid = layerValid && target is not null && !ReferenceEquals(target, this) &&
                    ReferenceEquals(GetAdornerLayer(target), this) && TryToRoot(target, out targetMatrix) &&
                    UpdateClip(slot, pair.Key, target, targetMatrix);
                if (slot.IsVisible != valid) slot.IsVisible = valid;
                if (!valid || target is null) continue;
                // Unchanged values are not written: a write boxes the value and invalidates the slot every frame.
                var transform = fromRoot.Concat(targetMatrix);
                if (!Same(slot.RenderTransform, transform)) slot.RenderTransform = transform;
                slot.Measure(target.LayoutRect.Width, target.LayoutRect.Height);
                DrawingFlowLayout.ArrangePhysical(slot, new Rect(0, 0, target.LayoutRect.Width, target.LayoutRect.Height));
            }
        }
        finally { _refreshing = false; }
    }
    // IsClipEnabled: clip to the bounds of the adorned element's clipping ancestors (root space, axis-aligned),
    // expressed in the slot's local space (the adorned element's). False when nothing of the adorner can show.
    private bool UpdateClip(Slot slot, IDrawingAdorner adorner, IDrawingElement target, DrawingTransform targetMatrix)
    {
        if (!GetIsClipEnabled(adorner as DrawingElement))
        {
            if (_clips.Remove(slot)) slot.ClearValue(ClipProperty);
            return true;
        }
        Rect? clip = null;
        for (var ancestor = target.VisualParent; ancestor is not null and not IDrawingRoot; ancestor = ancestor.VisualParent)
        {
            if (!ancestor.ClipToBounds || !TryToRoot(ancestor, out var matrix)) continue;
            var bounds = RootBounds(matrix, new Rect(0, 0, ancestor.LayoutRect.Width, ancestor.LayoutRect.Height));
            clip = clip is { } current ? Intersect(current, bounds) : bounds;
        }
        if (clip is not { } rect) { if (_clips.Remove(slot)) slot.ClearValue(ClipProperty); return true; }
        if (rect.Width <= 0 || rect.Height <= 0) return false;
        if (_clips.TryGetValue(slot, out var key) && key.Clip.Equals(rect) && Same(key.ToRoot, targetMatrix)) return true;
        _clips[slot] = (rect, targetMatrix);
        slot.Clip = DrawingGeometry.Rectangle(rect).Transform(targetMatrix.Inverse());
        return true;
    }
    // DrawingTransform has no Equals override; ValueType.Equals would box and reflect every frame.
    private static bool Same(DrawingTransform a, DrawingTransform b) => a.M11 == b.M11 && a.M12 == b.M12 && a.M21 == b.M21 &&
        a.M22 == b.M22 && a.OffsetX == b.OffsetX && a.OffsetY == b.OffsetY;
    private static Rect Intersect(Rect a, Rect b)
    {
        var left = Math.Max(a.X, b.X); var top = Math.Max(a.Y, b.Y);
        return new Rect(left, top, Math.Max(0, Math.Min(a.Right, b.Right) - left), Math.Max(0, Math.Min(a.Bottom, b.Bottom) - top));
    }
    private static Rect RootBounds(DrawingTransform matrix, Rect rect)
    {
        var a = matrix.TransformPoint(new Point(rect.X, rect.Y)); var b = matrix.TransformPoint(new Point(rect.Right, rect.Y));
        var c = matrix.TransformPoint(new Point(rect.X, rect.Bottom)); var d = matrix.TransformPoint(new Point(rect.Right, rect.Bottom));
        var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)); var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        var right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)); var bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
        return new Rect(left, top, right - left, bottom - top);
    }
    private static bool TryToRoot(IDrawingElement element, out DrawingTransform matrix)
    {
        matrix = DrawingTransform.Identity;
        for (var current = element; current is not null; current = current.VisualParent)
        {
            if (current.IsDisposed || !current.IsVisible) return false;
            if (current is IDrawingRoot) return true;
            var transform = DrawingPresentation.GetTransform(current);
            matrix = DrawingTransform.Translation(current.LayoutRect.X, current.LayoutRect.Y).Concat(transform).Concat(matrix);
        }
        return false;
    }
    protected override void OnDispose()
    {
        var cleanup = new DrawingNotificationBatch();
        var registration = _layoutRegistration; _layoutRegistration = null; cleanup.Dispose(registration);
        foreach (var adorner in _slots.Keys.ToArray()) cleanup.Run(() => Remove(adorner));
        cleanup.Run(base.OnDispose); cleanup.ThrowIfAny();
    }
}
