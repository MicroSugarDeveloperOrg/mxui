using System.Collections;

namespace MicroSugar.Mxui.Rendering.Composition;

public class CompositionContainerVisual : CompositionVisual
{
    public CompositionVisualCollection Children { get; }
    internal CompositionContainerVisual(MxuiCompositor compositor) : base(compositor) => Children = new(this);
    protected override void DisposeCore() { Children.Clear(); base.DisposeCore(); }
}

/// <summary>Explicit group boundary. Shared backend isolates only opacity, not an unconditional bitmap.</summary>
public sealed class CompositionLayerVisual : CompositionContainerVisual
{ internal CompositionLayerVisual(MxuiCompositor compositor) : base(compositor) { } }

public sealed class CompositionVisualCollection : IReadOnlyList<CompositionVisual>
{
    private readonly CompositionContainerVisual _owner;
    private readonly List<CompositionVisual> _items = new();
    internal CompositionVisualCollection(CompositionContainerVisual owner) => _owner = owner;
    public int Count { get { _owner.Compositor.CheckThread(); return _items.Count; } }
    public CompositionVisual this[int index] { get { _owner.Compositor.CheckThread(); return _items[index]; } }
    public void Add(CompositionVisual visual) => Insert(_items.Count, visual);
    public void Insert(int index, CompositionVisual visual)
    {
        _owner.CheckAccess();
        if (index < 0 || index > _items.Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (visual is null) throw new ArgumentNullException(nameof(visual));
        visual.CheckAccess();
        if (!ReferenceEquals(visual.Compositor, _owner.Compositor)) throw new InvalidOperationException("Visuals must share one compositor.");
        if (visual.Parent is not null) throw new InvalidOperationException("Visual already has a parent.");
        for (CompositionVisual? current = _owner; current is not null; current = current.Parent)
            if (ReferenceEquals(current, visual)) throw new InvalidOperationException("Composition visual cycle.");
        _items.Insert(index, visual); visual.Parent = _owner; _owner.Compositor.Invalidate();
    }
    public bool Remove(CompositionVisual visual)
    {
        _owner.Compositor.CheckThread();
        if (!_items.Remove(visual)) return false;
        visual.Parent = null; _owner.Compositor.Invalidate(); return true;
    }
    public void Clear()
    {
        _owner.Compositor.CheckThread();
        if (_items.Count == 0) return;
        foreach (var item in _items) item.Parent = null;
        _items.Clear(); _owner.Compositor.Invalidate();
    }
    public IEnumerator<CompositionVisual> GetEnumerator() { _owner.Compositor.CheckThread(); return _items.GetEnumerator(); }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
