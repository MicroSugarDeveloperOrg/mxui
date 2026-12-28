using System.Collections.Specialized;
using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;

internal sealed partial class DrawingDataGridView
{
    // Include filtered-out rows so a property edit can bring a row back into view.
    // Leave the normal, unfiltered virtualized IList path untouched.
    private bool _live, _observing;
    internal object? PendingLiveRefresh { get; set; }
    internal event Action? ObservedRowChanged;
    private readonly Dictionary<INotifyPropertyChanged, IDisposable> _observers = new(new Identity());
    private sealed class Identity : IEqualityComparer<INotifyPropertyChanged>
    {
        public bool Equals(INotifyPropertyChanged? x, INotifyPropertyChanged? y) => ReferenceEquals(x, y);
        public int GetHashCode(INotifyPropertyChanged obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
    }

    internal void SetLiveFiltering(bool active)
    {
        PendingLiveRefresh = null;
        _live = active;
        UpdateObservers();
    }

    private void UpdateObservers(NotifyCollectionChangedEventArgs? change = null)
    {
        if (!_live || _filter is null) { StopObserving(); return; }
        if (_observing && (change is null || change.Action == NotifyCollectionChangedAction.Move)) return;
        if (change is { Action: NotifyCollectionChangedAction.Add, NewItems: { } added })
        {
            foreach (var item in added) Observe(item);
            return;
        }
        StopObserving();
        _observing = true;
        for (int i = 0; i < _items.Count; i++) Observe(_items[i]);
    }

    private void Observe(object? item)
    {
        if (item is INotifyPropertyChanged row && !_observers.ContainsKey(row))
            _observers.Add(row, new DrawingWeakPropertySubscription<DrawingDataGridView>(row, this,
                static (view, _, _, _) => view.ObservedRowChanged?.Invoke()));
    }

    private void StopObserving()
    {
        foreach (var observer in _observers.Values) observer.Dispose();
        _observers.Clear();
        _observing = false;
    }
}
