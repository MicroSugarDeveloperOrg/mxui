using System.ComponentModel;
using System.Collections.Specialized;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Retain unchanged path publishers, not their values. All getters still run on refresh.</summary>
internal static class DrawingBindingPathSubscriptions
{
    private static readonly PropertyChangedEventArgs IndexerChanged = new("Item[]");
    internal static void ClearFrom(object?[] sources, IDisposable?[] subscriptions, int index)
    {
        for (; index < sources.Length; index++)
        {
            var lease = subscriptions[index];
            subscriptions[index] = null;
            sources[index] = null;
            lease?.Dispose();
        }
    }

    internal static void Update<T>(object?[] sources, IDisposable?[] subscriptions, int index,
        object source, bool observe, T observer, Action<T, object?, PropertyChangedEventArgs, int> changed,
        bool indexer = false) where T : class
    {
        if (ReferenceEquals(sources[index], source) &&
            (!observe || source is not INotifyPropertyChanged && (!indexer || source is not INotifyCollectionChanged) || subscriptions[index] is not null)) return;
        // An intermediate replacement invalidates the old suffix even if a later
        // getter fails. The still-valid prefix stays observed for recovery.
        ClearFrom(sources, subscriptions, index);
        sources[index] = source;
        if (observe && indexer && source is INotifyCollectionChanged collection)
            subscriptions[index] = new DrawingWeakCollectionSubscription<T>(collection, observer,
                (owner, sender, _) => changed(owner, sender, IndexerChanged, index));
        else if (observe && source is INotifyPropertyChanged notifier)
        {
            using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Binding.Path.Subscribe", nameof(DrawingBindingPathSubscriptions));
            subscriptions[index] = new DrawingWeakPropertySubscription<T>(notifier, observer, changed, index);
        }
    }
}
