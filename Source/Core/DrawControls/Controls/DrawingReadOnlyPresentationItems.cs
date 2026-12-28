using System.Collections;
using System.Collections.Specialized;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Indexed, observable read-only facade; does not copy the full list on selection or scrolling.</summary>
internal sealed class DrawingReadOnlyPresentationItems : IList, INotifyCollectionChanged, IDisposable
{
    private IList _source;
    private INotifyCollectionChanged? _observed;
    private readonly IDisposable? _sourceSubscription;
    internal DrawingReadOnlyPresentationItems(IList source)
    {
        _source = source; _observed = source as INotifyCollectionChanged;
        if (_observed is not null) _sourceSubscription = new DrawingWeakCollectionSubscription<DrawingReadOnlyPresentationItems>(_observed, this, static (owner, sender, args) => owner.Changed(sender, args));
    }
    internal bool Wraps(IEnumerable source) => ReferenceEquals(_source, source);
    public event NotifyCollectionChangedEventHandler? CollectionChanged;
    private void Changed(object? sender, NotifyCollectionChangedEventArgs args) => CollectionChanged?.Invoke(this, args);
    public int Count => _source.Count;
    public object? this[int index] { get => _source[index]; set => throw ReadOnly(); }
    public bool IsReadOnly => true;
    public bool IsFixedSize => true;
    public bool IsSynchronized => false;
    public object SyncRoot => this;
    public int IndexOf(object? value) => _source.IndexOf(value);
    public bool Contains(object? value) => _source.Contains(value);
    public void CopyTo(Array array, int index) => _source.CopyTo(array, index);
    public IEnumerator GetEnumerator() => _source.GetEnumerator();
    public int Add(object? value) => throw ReadOnly();
    public void Clear() => throw ReadOnly();
    public void Insert(int index, object? value) => throw ReadOnly();
    public void Remove(object? value) => throw ReadOnly();
    public void RemoveAt(int index) => throw ReadOnly();
    private static NotSupportedException ReadOnly() => new("Presentation data is read-only.");
    public void Dispose()
    { var observed = _observed; _observed = null; CollectionChanged = null; _source = Array.Empty<object?>(); _sourceSubscription?.Dispose(); }
}
