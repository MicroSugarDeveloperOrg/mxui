namespace MicroSugar.Mxui.DrawControls;

// Standard Visual.Bounds and Layoutable.LayoutUpdated.
public abstract partial class DrawingElement
{
    /// <summary>The arranged rectangle in the parent's coordinate space (same as <see cref="LayoutRect"/>).</summary>
    public Rect Bounds => LayoutRect;

    private EventHandler? _layoutUpdated;
    private static readonly List<WeakReference<DrawingElement>> s_layoutUpdatedSubscribers = new();
    private static readonly object s_layoutUpdatedGate = new();

    /// <summary>Raised after a layout pass of the element's scene completes (whether or not this element moved).</summary>
    public event EventHandler? LayoutUpdated
    {
        add
        {
            if (value is null) return;
            if (_layoutUpdated is null) lock (s_layoutUpdatedGate) s_layoutUpdatedSubscribers.Add(new WeakReference<DrawingElement>(this));
            _layoutUpdated += value;
        }
        remove => _layoutUpdated -= value;
    }

    private static void RaiseLayoutUpdated(DrawingElement scene)
    {
        List<DrawingElement> targets;
        lock (s_layoutUpdatedGate)
        {
            if (s_layoutUpdatedSubscribers.Count == 0) return;
            targets = new();
            s_layoutUpdatedSubscribers.RemoveAll(reference =>
            {
                if (!reference.TryGetTarget(out var element) || element.IsDisposed || element._layoutUpdated is null) return true;
                targets.Add(element);
                return false;
            });
        }
        foreach (var element in targets)
            if (!element.IsDisposed && ReferenceEquals(DrawingTree.GetVisualRoot(element), scene))
                element._layoutUpdated?.Invoke(element, EventArgs.Empty);
    }
}
