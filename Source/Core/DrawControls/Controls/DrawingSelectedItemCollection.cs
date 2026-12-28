using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>The selected items of a <see cref="DrawingListBox"/>, as WPF <c>ListBox.SelectedItems</c>: one
/// instance for the control's lifetime, updated in place and writable. Writes go through the list's
/// selection, so <see cref="DrawingListBox.SelectedIndex"/>, <see cref="DrawingListBox.SelectedItem"/> and
/// <see cref="DrawingListBox.SelectionChanged"/> follow each write once. Members are in item order.</summary>
public sealed class DrawingSelectedItemCollection : IList, IList<object?>, IReadOnlyList<object?>, INotifyCollectionChanged, INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs CountChanged = new(nameof(Count));
    private static readonly PropertyChangedEventArgs IndexerChanged = new("Item[]");
    private readonly DrawingListBox _owner;
    private object?[] _items = Array.Empty<object?>();

    internal DrawingSelectedItemCollection(DrawingListBox owner) => _owner = owner;

    public event NotifyCollectionChangedEventHandler? CollectionChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public int Count => _items.Length;
    public object? this[int index]
    {
        get => (uint)index < (uint)_items.Length ? _items[index] : throw new ArgumentOutOfRangeException(nameof(index));
        set
        {
            if ((uint)index >= (uint)_items.Length) throw new ArgumentOutOfRangeException(nameof(index));
            _owner.ReplaceSelectedItem(index, value);
        }
    }
    bool ICollection<object?>.IsReadOnly => false;
    bool IList.IsReadOnly => false;
    bool IList.IsFixedSize => false;
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;

    /// <summary>Select the first unselected occurrence of <paramref name="item"/>. Items outside the list are ignored.
    /// In single selection a second item throws: assign <see cref="DrawingListBox.SelectedItem"/> instead.</summary>
    public void Add(object? item) => _owner.AddSelectedItem(item);
    /// <summary>Unselect the first selected occurrence of <paramref name="item"/>.</summary>
    public bool Remove(object? item) => _owner.RemoveSelectedItem(item);
    void IList.Remove(object? value) => Remove(value);
    public void RemoveAt(int index)
    {
        if ((uint)index >= (uint)_items.Length) throw new ArgumentOutOfRangeException(nameof(index));
        _owner.RemoveSelectedAt(index);
    }
    /// <summary>Same as <see cref="Add"/>: members stay in item order, so the position is not used.</summary>
    public void Insert(int index, object? item)
    {
        if ((uint)index > (uint)_items.Length) throw new ArgumentOutOfRangeException(nameof(index));
        Add(item);
    }
    public void Clear() => _owner.ClearSelection();
    public bool Contains(object? item) => IndexOf(item) >= 0;
    public int IndexOf(object? item)
    {
        for (var i = 0; i < _items.Length; i++) if (Equals(_items[i], item)) return i;
        return -1;
    }
    public void CopyTo(object?[] array, int arrayIndex) => _items.CopyTo(array, arrayIndex);
    void ICollection.CopyTo(Array array, int index) => _items.CopyTo(array, index);
    public IEnumerator<object?> GetEnumerator() => ((IEnumerable<object?>)_items).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();
    int IList.Add(object? value)
    {
        Add(value);
        // The position of the occurrence this call selected, or -1 when nothing was added.
        return _owner.LastAddedSelectionPosition;
    }

    internal object?[] Snapshot => _items;
    // What CollectionChanged observers were last told. A selection handler may publish again before the outer
    // publication notifies; diffing from here keeps every notification consistent with its observers.
    private object?[] _announced = Array.Empty<object?>();

    internal void Update(object?[] next) => _items = next;

    /// <summary>Announce the members committed since the last announcement, after the owner's selection
    /// properties have committed.</summary>
    internal void RaiseChanged()
    {
        var previous = _announced; var next = _items;
        if (ReferenceEquals(previous, next) || SameSequence(previous, next)) { _announced = next; return; }
        _announced = next;
        NotifyCollectionChangedEventArgs change = new(NotifyCollectionChangedAction.Reset);
        if (next.Length == previous.Length + 1 && InsertedPosition(previous, next) is var added and >= 0)
            change = new(NotifyCollectionChangedAction.Add, next[added], added);
        else if (previous.Length == next.Length + 1 && InsertedPosition(next, previous) is var removed and >= 0)
            change = new(NotifyCollectionChangedAction.Remove, previous[removed], removed);
        if (previous.Length != next.Length) PropertyChanged?.Invoke(this, CountChanged);
        PropertyChanged?.Invoke(this, IndexerChanged);
        CollectionChanged?.Invoke(this, change);
    }

    internal void Detach() => _items = _announced = Array.Empty<object?>();

    private static bool SameSequence(object?[] left, object?[] right)
    {
        if (left.Length != right.Length) return false;
        for (var i = 0; i < left.Length; i++) if (!DrawingListBox.SameSelectionItem(left[i], right[i])) return false;
        return true;
    }

    // The single position at which longer equals shorter with one member inserted, else -1.
    private static int InsertedPosition(object?[] shorter, object?[] longer)
    {
        var position = 0;
        while (position < shorter.Length && DrawingListBox.SameSelectionItem(shorter[position], longer[position])) position++;
        for (var i = position; i < shorter.Length; i++) if (!DrawingListBox.SameSelectionItem(shorter[i], longer[i + 1])) return -1;
        return position;
    }
}
