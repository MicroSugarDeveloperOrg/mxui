namespace MicroSugar.Mxui.DrawControls;

internal interface IDrawingOptionalResourceHost
{
    bool UsesDefaultResources { get; }
    DrawingResourceDictionary? ExistingResources { get; }
}

/// <summary>Retain common dictionary observers when only an outer scope changes.</summary>
internal static class DrawingResourceSubscriptions
{
    internal static DrawingResourceDictionary? GetExistingResources(IDrawingElement element)
        => element is IDrawingOptionalResourceHost optional && optional.UsesDefaultResources
            ? optional.ExistingResources
            : element.Resources;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, List<Subscription>> Listeners = new();
    private sealed class Subscription
    {
        internal readonly DrawingResourceDictionary Source;
        internal readonly EventHandler<DrawingResourceChangedEventArgs> Callback;
        internal readonly Forwarder Observer;
        internal Subscription(DrawingResourceDictionary source, EventHandler<DrawingResourceChangedEventArgs> callback)
        { Source = source; Callback = callback; Observer = new Forwarder(this); }
    }
    private sealed class Forwarder(Subscription subscription) : IDrawingResourceObserver
    {
        private readonly WeakReference<Subscription> _subscription = new(subscription);
        public bool IsAlive => _subscription.TryGetTarget(out _);
        public void Changed(DrawingResourceDictionary source, DrawingResourceChangedEventArgs args)
        {
            if (_subscription.TryGetTarget(out var current)) current.Callback(source, args);
            else source.RemoveObserver(this);
        }
    }
    internal static void Add(DrawingResourceDictionary source, EventHandler<DrawingResourceChangedEventArgs> callback)
    {
        if (callback.Target is not { } listener) { source.Changed += callback; return; }
        var subscriptions = Listeners.GetValue(listener, static _ => new());
        var subscription = new Subscription(source, callback);
        subscriptions.Add(subscription); source.AddObserver(subscription.Observer);
    }
    internal static void Remove(DrawingResourceDictionary source, EventHandler<DrawingResourceChangedEventArgs> callback)
    {
        if (callback.Target is not { } listener) { source.Changed -= callback; return; }
        if (!Listeners.TryGetValue(listener, out var subscriptions)) return;
        for (var index = subscriptions.Count - 1; index >= 0; index--)
        {
            var subscription = subscriptions[index];
            if (!ReferenceEquals(source, subscription.Source) || callback != subscription.Callback) continue;
            subscriptions.RemoveAt(index); source.RemoveObserver(subscription.Observer); break;
        }
        if (subscriptions.Count == 0) Listeners.Remove(listener);
    }

    private sealed class Identity : IEqualityComparer<IDrawingElement>
    {
        internal static readonly Identity Instance = new();
        public bool Equals(IDrawingElement? left, IDrawingElement? right) => ReferenceEquals(left, right);
        public int GetHashCode(IDrawingElement element) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(element);
    }
    private sealed class Traversal
    {
        internal readonly List<DrawingResourceDictionary> Dictionaries = new();
        internal readonly HashSet<IDrawingElement> Elements = new(Identity.Instance);
    }
    [ThreadStatic] private static Stack<Traversal>? _traversals;
    internal static void Update(IDrawingElement? target, List<DrawingResourceDictionary> subscriptions,
        EventHandler<DrawingResourceChangedEventArgs> changed)
    {
        // Observe only dictionaries that exist. Reading Resources would create an
        // empty dictionary on every ancestor and observe each of them; an element
        // that creates its dictionary later notifies its subtree to rewire.
        // Loaded/root notifications often leave the lookup chain unchanged.
        // Compare that bounded chain before allocating a new list/identity set.
        // A cycle or repeated dictionary falls through to the deduplicating walk.
        var unchanged = target;
        var index = 0;
        var steps = 0;
        while (unchanged is not null)
        {
            // Nodes without a dictionary do not advance the index; bound a cyclic chain.
            if (++steps > 4096) break;
            if (GetExistingResources(unchanged) is { } existing)
            {
                if (index >= subscriptions.Count || !ReferenceEquals(existing, subscriptions[index])) break;
                index++;
            }
            unchanged = unchanged.LogicalParent ?? unchanged.TemplatedParent;
        }
        if (unchanged is null && index == subscriptions.Count) return;
        var pool = _traversals ??= new();
        var traversal = pool.Count == 0 ? new Traversal() : pool.Pop();
        try
        {
            var next = traversal.Dictionaries; var seen = traversal.Elements;
            for (var node = target; node is not null && seen.Add(node); node = node.LogicalParent ?? node.TemplatedParent)
                if (GetExistingResources(node) is { } resources && !next.Contains(resources)) next.Add(resources);
            foreach (var dictionary in subscriptions)
                if (!next.Contains(dictionary)) Remove(dictionary, changed);
            foreach (var dictionary in next)
                if (!subscriptions.Contains(dictionary)) Add(dictionary, changed);
            subscriptions.Clear(); subscriptions.AddRange(next);
        }
        finally
        {
            var retain = traversal.Elements.Count <= 256 && traversal.Dictionaries.Count <= 256 && pool.Count < 4;
            traversal.Elements.Clear(); traversal.Dictionaries.Clear();
            if (retain) pool.Push(traversal);
        }
    }
}
