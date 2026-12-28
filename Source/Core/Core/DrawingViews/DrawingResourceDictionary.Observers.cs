namespace MicroSugar.Mxui.DrawControls;

internal interface IDrawingResourceObserver
{
    bool IsAlive { get; }
    void Changed(DrawingResourceDictionary source, DrawingResourceChangedEventArgs args);
}

public sealed partial class DrawingResourceDictionary
{
    // Unlike a multicast delegate, removing a framework listener does not copy
    // the other listeners of an application-wide resource scope.
    // Element-local dictionaries usually have only a few observers; keep them in
    // a small list and promote to dictionary + linked list only above 16.
    private const int SmallObserverLimit = 16;
    private List<IDrawingResourceObserver>? _smallObservers;
    private Dictionary<IDrawingResourceObserver, LinkedListNode<IDrawingResourceObserver>>? _observers;
    private LinkedList<IDrawingResourceObserver>? _observerOrder;
    private int _nextObserverPrune = 64;

    internal void AddObserver(IDrawingResourceObserver observer)
    {
        if (_observers is null)
        {
            var small = _smallObservers ??= new();
            if (small.Contains(observer)) return;
            if (small.Count < SmallObserverLimit) { small.Add(observer); return; }
            _observers = new();
            _observerOrder = new();
            foreach (var existing in small)
                _observers.Add(existing, _observerOrder.AddLast(existing));
            _smallObservers = null;
        }
        if (_observers.ContainsKey(observer)) return;
        if (_observers.Count >= _nextObserverPrune)
        {
            for (var node = _observerOrder!.First; node is not null;)
            {
                var next = node.Next;
                if (!node.Value.IsAlive) RemoveObserver(node.Value);
                node = next;
            }
            _nextObserverPrune = Math.Max(64, _observers.Count * 2);
        }
        _observers.Add(observer, _observerOrder!.AddLast(observer));
    }

    internal void RemoveObserver(IDrawingResourceObserver observer)
    {
        if (_smallObservers is not null) { _smallObservers.Remove(observer); return; }
        if (_observers is null || !_observers.TryGetValue(observer, out var node)) return;
        _observers.Remove(observer);
        _observerOrder!.Remove(node);
    }

    private IDrawingResourceObserver[] SnapshotObservers()
    {
        if (_smallObservers is { Count: > 0 } small) return small.ToArray();
        return _observerOrder is { Count: > 0 } ? _observerOrder.ToArray() : Array.Empty<IDrawingResourceObserver>();
    }

    private bool ContainsObserver(IDrawingResourceObserver observer)
        => _smallObservers is not null ? _smallObservers.Contains(observer) : _observers?.ContainsKey(observer) == true;

    private void NotifyObservers(IDrawingResourceObserver[] snapshot, DrawingResourceChangedEventArgs args, ref List<Exception>? errors)
    {
        foreach (var observer in snapshot)
        {
            if (!ContainsObserver(observer)) continue;
            if (!observer.IsAlive) { RemoveObserver(observer); continue; }
            try { observer.Changed(this, args); }
            catch (Exception error) { (errors ??= new()).Add(error); }
        }
    }
}
