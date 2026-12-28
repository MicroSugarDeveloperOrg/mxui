using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Unprojected IList stays borrowed/O(1). Explicit sort/filter/group builds an index projection.</summary>
internal sealed partial class DrawingDataGridView : IList, INotifyCollectionChanged, IDisposable
{
    private readonly IEnumerable? _source;
    private IList _items;
    internal IList SourceRows => _items;
    private int[]? _order;
    private int[]? _reverse;
    private object?[][]? _keys;
    private (IDrawingDataGridValueAccessor Accessor, ListSortDirection Direction)[] _sort = Array.Empty<(IDrawingDataGridValueAccessor, ListSortDirection)>();
    private readonly IDisposable? _sourceSubscription;
    public DrawingDataGridView(IEnumerable? source)
    { _source = source; _items = source as IList ?? source?.Cast<object?>().ToArray() ?? Array.Empty<object?>();
        if (source is INotifyCollectionChanged observed) _sourceSubscription = new DrawingWeakCollectionSubscription<DrawingDataGridView>(
            observed, this, static (view, sender, args) => view.Changed(sender, args)); }
    public event NotifyCollectionChangedEventHandler? CollectionChanged;
    internal event Action<NotifyCollectionChangedEventArgs>? SortedSourceChanging;
    internal event Action? SortedSourceChanged;
    public void Refresh()
    { if (_source is not IList) _items = _source?.Cast<object?>().ToArray() ?? Array.Empty<object?>(); BuildOrder(); CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset)); }
    private void Changed(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_source is not IList) _items = _source?.Cast<object?>().ToArray() ?? Array.Empty<object?>();
        if (_observing) UpdateObservers(e);
        if (_sort.Length > 0 || _filter is not null || _groupDescriptions.Length > 0)
        {
            SortedSourceChanging?.Invoke(e);
            // An incremental insert only tests the new rows. Include dirty old rows before
            // this collection change supersedes the queued live refresh.
            if (PendingLiveRefresh is not null || _groupDescriptions.Length > 0 || !UpdateOrder(e)) BuildOrder();
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));
            SortedSourceChanged?.Invoke();
        }
        else CollectionChanged?.Invoke(this, e);
    }
    public void Sort((IDrawingDataGridValueAccessor Accessor, ListSortDirection Direction)[] descriptions, Action? accepted = null)
    {
        // Project/compare before publishing: a faulty application getter/comparer must
        // not leave a new sort description paired with the old index/key projection.
        var (order, keys, groups) = BuildProjection(descriptions);
        _sort = descriptions; _keys = keys; Groups = groups;
        if (order is null) _order = _reverse = null; else PublishOrder(order);
        accepted?.Invoke();
        CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));
    }
    private object?[][] CreateKeys() => _sort.Select(_ => new object?[_items.Count]).ToArray();
    private void BuildOrder()
    {
        var (order, keys, groups) = BuildProjection(_sort); _keys = keys; Groups = groups;
        if (order is null) _order = _reverse = null; else PublishOrder(order);
    }
    private (int[]? Order, object?[][]? Keys, IReadOnlyList<DrawingDataGridGroup> Groups) BuildProjection((IDrawingDataGridValueAccessor Accessor, ListSortDirection Direction)[] sorts)
    {
        if (sorts.Length == 0 && _filter is null && _groupDescriptions.Length == 0) return (null, null, Array.Empty<DrawingDataGridGroup>());
        var selected = new List<int>(_items.Count); var keys = sorts.Select(_ => new object?[_items.Count]).ToArray();
        for (var i = 0; i < _items.Count; i++)
        {
            var item = _items[i]; if (_filter is not null && !_filter(item)) continue;
            selected.Add(i); for (var key = 0; key < sorts.Length; key++) keys[key][i] = sorts[key].Accessor.Read(item);
        }
        var order = selected.ToArray();
        if (sorts.Length > 0) Array.Sort(order, (left, right) => CompareIndexes(sorts, keys, left, right));
        var grouped = GroupOrder(order);
        return (grouped.Order, keys, grouped.Groups);
    }
    private int CompareIndexes(int left, int right) => CompareIndexes(_sort, _keys!, left, right);
    private static int CompareIndexes((IDrawingDataGridValueAccessor Accessor, ListSortDirection Direction)[] sorts, object?[][] keys, int left, int right)
    {
        for (var key = 0; key < sorts.Length; key++)
        {
            var sort = sorts[key]; var values = keys[key];
            var result = sort.Direction == ListSortDirection.Ascending ? sort.Accessor.Compare(values[left], values[right]) : sort.Accessor.Compare(values[right], values[left]);
            if (result != 0) return result;
        }
        return left.CompareTo(right);
    }
    private void PublishOrder(int[] order)
    { _order = order; _reverse = Enumerable.Repeat(-1, _items.Count).ToArray(); for (var i = 0; i < order.Length; i++) _reverse[order[i]] = i; }
    private bool UpdateOrder(NotifyCollectionChangedEventArgs e)
    {
        if (_order is null || _keys is null || e.Action == NotifyCollectionChangedAction.Reset ||
            e.Action == NotifyCollectionChangedAction.Add && e.NewStartingIndex < 0 ||
            e.Action != NotifyCollectionChangedAction.Add && e.OldStartingIndex < 0) return false;
        var keys = CreateKeys(); var order = new List<int>(_items.Count);
        foreach (var source in _order)
        {
            var index = MapSourceIndex(source, e);
            if (index >= 0) { for (var key = 0; key < _sort.Length; key++) keys[key][index] = _keys[key][source]; order.Add(index); }
        }
        _keys = keys;
        if (e.Action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Replace)
        {
            for (var index = e.NewStartingIndex; index < e.NewStartingIndex + (e.NewItems?.Count ?? 0); index++)
            {
                var item = _items[index]; if (_filter is not null && !_filter(item)) continue;
                for (var key = 0; key < _sort.Length; key++) keys[key][index] = _sort[key].Accessor.Read(item);
                var position = order.BinarySearch(index, Comparer<int>.Create(CompareIndexes)); order.Insert(position < 0 ? ~position : position, index);
            }
        }
        // A move changes occurrence tie order, but reuses every projected key.
        if (e.Action == NotifyCollectionChangedAction.Move) order.Sort(CompareIndexes);
        PublishOrder(order.ToArray()); return true;
    }
    internal static int MapSourceIndex(int index, NotifyCollectionChangedEventArgs e)
    {
        var oldCount = e.OldItems?.Count ?? 0; var newCount = e.NewItems?.Count ?? 0;
        return e.Action switch
        {
            NotifyCollectionChangedAction.Add => index >= e.NewStartingIndex ? index + newCount : index,
            NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace => index < e.OldStartingIndex ? index : index < e.OldStartingIndex + oldCount ? -1 : index + newCount - oldCount,
            NotifyCollectionChangedAction.Move => index >= e.OldStartingIndex && index < e.OldStartingIndex + oldCount ? e.NewStartingIndex + index - e.OldStartingIndex :
                e.NewStartingIndex < e.OldStartingIndex && index >= e.NewStartingIndex && index < e.OldStartingIndex ? index + oldCount :
                e.NewStartingIndex > e.OldStartingIndex && index >= e.OldStartingIndex + oldCount && index < e.NewStartingIndex + oldCount ? index - oldCount : index,
            _ => -1
        };
    }
    public int SourceIndex(int index) => _order is null ? index : _order[index];
    public int ViewIndex(int index) => index < 0 || index >= _items.Count ? -1 : _reverse is null ? index : _reverse[index];
    public int Count => _order?.Length ?? _items.Count;
    public object? this[int index] { get => _items[SourceIndex(index)]; set => throw new NotSupportedException(); }
    public int IndexOf(object? value) { for (var i = 0; i < Count; i++) if (ReferenceEquals(this[i], value) || Equals(this[i], value)) return i; return -1; }
    public bool Contains(object? value) => IndexOf(value) >= 0;
    public IEnumerator GetEnumerator() { for (var i = 0; i < Count; i++) yield return this[i]; }
    public void CopyTo(Array array, int index) { for (var i = 0; i < Count; i++) array.SetValue(this[i], index + i); }
    public bool IsReadOnly => true;
    public bool IsFixedSize => true;
    public bool IsSynchronized => false;
    public object SyncRoot => this;
    public int Add(object? value) => throw new NotSupportedException();
    public void Clear() => throw new NotSupportedException();
    public void Insert(int index, object? value) => throw new NotSupportedException();
    public void Remove(object? value) => throw new NotSupportedException();
    public void RemoveAt(int index) => throw new NotSupportedException();
    public void Dispose() { ObservedRowChanged = null; StopObserving(); _sourceSubscription?.Dispose(); _items = Array.Empty<object?>(); _order = _reverse = null; _keys = null; _filter = null; _sort = Array.Empty<(IDrawingDataGridValueAccessor, ListSortDirection)>(); _groupDescriptions = Array.Empty<DrawingDataGridGroupDescription>(); Groups = Array.Empty<DrawingDataGridGroup>(); CollectionChanged = null; SortedSourceChanging = null; SortedSourceChanged = null; }
}
