namespace MicroSugar.Mxui.DrawControls;

/// <summary>A realized item container and its item index (standard ContainerPrepared).</summary>
public sealed class DrawingContainerPreparedEventArgs(DrawingItemContainer container, int index) : EventArgs
{
    public DrawingItemContainer Container { get; } = container;
    public int Index { get; } = index;
}
/// <summary>A realized container whose item index changed (standard ContainerIndexChanged).</summary>
public sealed class DrawingContainerIndexChangedEventArgs(DrawingItemContainer container, int oldIndex, int newIndex) : EventArgs
{
    public DrawingItemContainer Container { get; } = container;
    public int OldIndex { get; } = oldIndex;
    public int NewIndex { get; } = newIndex;
}
/// <summary>A container about to be removed from realization (standard ContainerClearing).</summary>
public sealed class DrawingContainerClearingEventArgs(DrawingItemContainer container) : EventArgs
{
    public DrawingItemContainer Container { get; } = container;
}

// Standard ItemsControl container events. Tracking starts with the first subscriber (no cost otherwise): each
// structural update compares the realized containers with the last published set - new ones are prepared, moved ones
// report their index change; containers leaving realization report clearing before they are detached.
public partial class DrawingItemsControl
{
    private EventHandler<DrawingContainerPreparedEventArgs>? _containerPrepared;
    private EventHandler<DrawingContainerIndexChangedEventArgs>? _containerIndexChanged;
    private EventHandler<DrawingContainerClearingEventArgs>? _containerClearing;
    private Dictionary<DrawingItemContainer, int>? _publishedContainers;

    public event EventHandler<DrawingContainerPreparedEventArgs>? ContainerPrepared
    { add { _containerPrepared += value; StartContainerTracking(); } remove => _containerPrepared -= value; }
    public event EventHandler<DrawingContainerIndexChangedEventArgs>? ContainerIndexChanged
    { add { _containerIndexChanged += value; StartContainerTracking(); } remove => _containerIndexChanged -= value; }
    public event EventHandler<DrawingContainerClearingEventArgs>? ContainerClearing
    { add { _containerClearing += value; StartContainerTracking(); } remove => _containerClearing -= value; }

    /// <summary>Item index of the realized container at <paramref name="position"/> in <see cref="ItemContainers"/>.</summary>
    protected int ContainerItemIndex(int position) => _realizationIndexes is { } sparse && position < sparse.Length ? sparse[position] : _realizationStart + position;

    /// <summary>Begins container tracking (also for a forwarding owner); the current containers count as already published.</summary>
    protected void StartContainerTracking()
    {
        if (_publishedContainers is not null) return;
        _publishedContainers = new(DrawingElementIdentityComparer.Instance);
        for (var i = 0; i < _containers.Count; i++) _publishedContainers[_containers[i]] = ContainerItemIndex(i);
    }

    /// <summary>The ListBox whose rows this control generates; it raises the same container events.</summary>
    protected virtual DrawingListBox? ContainerEventOwner => null;
    internal void BeginForwardingContainers() => StartContainerTracking();
    protected virtual void OnContainerPrepared(DrawingContainerPreparedEventArgs e) { _containerPrepared?.Invoke(this, e); ContainerEventOwner?.RaiseContainerPrepared(e); }
    protected virtual void OnContainerIndexChanged(DrawingContainerIndexChangedEventArgs e) { _containerIndexChanged?.Invoke(this, e); ContainerEventOwner?.RaiseContainerIndexChanged(e); }
    protected virtual void OnContainerClearing(DrawingContainerClearingEventArgs e) { _containerClearing?.Invoke(this, e); ContainerEventOwner?.RaiseContainerClearing(e); }

    private void PublishContainerClearing(DrawingItemContainer container)
    {
        if (_publishedContainers is null || !_publishedContainers.Remove(container)) return;
        OnContainerClearing(new DrawingContainerClearingEventArgs(container));
    }

    private void PublishContainerChanges()
    {
        if (IsDisposed) return;
        if (AlternationCount > 0) UpdateAlternationIndexes(AlternationCount);
        PositionsChanged?.Invoke(this, EventArgs.Empty);
        if (_publishedContainers is not { } published || IsDisposed) return;
        var prepared = new List<DrawingContainerPreparedEventArgs>();
        var moved = new List<DrawingContainerIndexChangedEventArgs>();
        var current = new HashSet<DrawingItemContainer>(DrawingElementIdentityComparer.Instance);
        for (var i = 0; i < _containers.Count; i++)
        {
            var container = _containers[i]; var index = ContainerItemIndex(i);
            current.Add(container);
            if (!published.TryGetValue(container, out var old)) prepared.Add(new(container, index));
            else if (old != index) moved.Add(new(container, old, index));
            published[container] = index;
        }
        // Containers that left without passing RemovePrepared (e.g. disposed by a rebuild) are cleared too.
        foreach (var stale in published.Keys.Where(c => !current.Contains(c)).ToList())
        { published.Remove(stale); OnContainerClearing(new DrawingContainerClearingEventArgs(stale)); }
        foreach (var e in prepared) { RaisePreparingContainer(e); OnContainerPrepared(e); }
        foreach (var e in moved) OnContainerIndexChanged(e);
    }
}
