using System.Collections.Specialized;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Tracks only the active scope chain; detached/disposed presentations release all subscriptions.</summary>
internal sealed class DrawingDataTemplateObserver : IDisposable
{
    private readonly IDrawingElement _target;
    private readonly Action _changed;
    private DrawingDataTemplateCollection[] _collections = Array.Empty<DrawingDataTemplateCollection>();
    private bool _disposed;
    private readonly Dictionary<DrawingDataTemplateCollection, IDisposable> _subscriptions = new();
    internal DrawingDataTemplateObserver(IDrawingElement target, Action changed)
    {
        _target = target; _changed = changed;
        target.AncestryChanged += AncestryChanged;
        Rebind();
    }
    private void Rebind()
    {
        if (SubscriptionsUnchanged()) return;
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.DataTemplate.Rewire", nameof(DrawingDataTemplateObserver));
        var next = DrawingTree.DataTemplateHosts(_target).Select(host => host.DataTemplates).Distinct().ToArray();
        // Keep common hosts subscribed. Template parts often receive several ancestry
        // notifications while only an outer scope changes; reordering every common
        // multicast subscription is both expensive and unnecessary.
        foreach (var collection in _collections)
            if (!next.Contains(collection)) { _subscriptions[collection].Dispose(); _subscriptions.Remove(collection); }
        foreach (var collection in next)
            if (!_collections.Contains(collection)) _subscriptions.Add(collection, new DrawingWeakCollectionSubscription<DrawingDataTemplateObserver>(collection, this, static (observer, sender, args) => observer.Changed(sender, args)));
        _collections = next;
    }
    private bool SubscriptionsUnchanged()
    {
        IDrawingElement? node = _target;
        var index = 0;
        // Bound foreign non-host chains/cycles. If comparison is inconclusive,
        // use the existing deduplicating traversal instead of skipping a rebind.
        var remaining = _collections.Length + 1;
        while (node is not null && remaining-- > 0)
        {
            if (node is IDrawingDataTemplateHost host &&
                (index >= _collections.Length || !ReferenceEquals(host.DataTemplates, _collections[index++]))) return false;
            if (node is IDrawingDataTemplateFallbackHost scene)
            {
                var fallback = scene.DataTemplateFallbackHosts;
                for (var i = 0; i < fallback.Count; i++)
                    if (index >= _collections.Length || !ReferenceEquals(fallback[i].DataTemplates, _collections[index++])) return false;
            }
            node = node.LogicalParent ?? node.TemplatedParent;
        }
        return node is null && index == _collections.Length;
    }
    private void AncestryChanged(object? sender, EventArgs e)
    {
        if (_disposed || _target.IsDisposed) return;
        if (!DrawingStyleUpdateBatch.Defer(this, RefreshAncestry)) RefreshAncestry();
    }
    private void RefreshAncestry()
    { if (_disposed || _target.IsDisposed) return; Rebind(); _changed(); }
    private void Changed(object? sender, NotifyCollectionChangedEventArgs e)
    { if (!_disposed && !_target.IsDisposed) _changed(); }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        DrawingStyleUpdateBatch.Forget(this);
        _target.AncestryChanged -= AncestryChanged;
        foreach (var subscription in _subscriptions.Values) subscription.Dispose();
        _subscriptions.Clear();
        _collections = Array.Empty<DrawingDataTemplateCollection>();
    }
}
