using System.Collections.Specialized;
using System.ComponentModel;
namespace MicroSugar.Mxui;

/// <summary>
/// Native Grid 的内部布局快照，包含显式与隐式轨道。属性变化通过独立事件订阅通知，
/// 不抢占定义对象的单一 Owner 回调；公开源集合不包含这里追加的隐式轨道。
///
/// <para>
/// 不直接引用 Grid 类 —— Grid 在 Controls 程序集，本类在 Core/Views 程序集，
/// 反向依赖会成环。这里改用 <see cref="Action"/> 委托由 Grid 自己
/// 注入：构造时传 <c>() => InvalidateMeasure()</c> 即可。
/// </para>
/// </summary>
internal sealed class GridDefinitionCollection<T> : IList<T>, INotifyCollectionChanged
    where T : BindableObject
{
    private readonly Action _onMutate;
    private readonly bool _isRow;
    private readonly List<T> _items = new();
    public event NotifyCollectionChangedEventHandler? CollectionChanged;
    private void Changed() { _onMutate(); CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset)); }
    private void Mutated(object? sender, PropertyChangedEventArgs args) { if (sender is T item) SetOwner?.Invoke(item); _onMutate(); }

    internal GridDefinitionCollection(Action onMutate, bool isRow)
    {
        _onMutate = onMutate ?? throw new ArgumentNullException(nameof(onMutate));
        _isRow = isRow;
    }

    /// <summary>让 definition 关联到所属 Grid。外部（Grid 自身）调用，避免此处引用 Grid 类型。</summary>
    internal Action<object>? SetOwner { get; set; }

    /// <summary>让 definition 解除关联。外部（Grid 自身）调用。</summary>
    internal Action<object>? ClearOwner { get; set; }

    private void Attach(T item)
    {
        if (item is null) return;
        SetOwner?.Invoke(item);
        item.PropertyChanged += Mutated;
    }

    private void Detach(T item)
    {
        if (item is null) return;
        ClearOwner?.Invoke(item);
        item.PropertyChanged -= Mutated;
    }

    public T this[int index]
    {
        get => _items[index];
        set
        {
            Detach(_items[index]);
            _items[index] = value;
            Attach(value);
            Changed();
        }
    }

    public int Count => _items.Count;
    public bool IsReadOnly => false;

    public void Add(T item)
    {
        _items.Add(item);
        Attach(item);
        Changed();
    }

    public void Clear()
    {
        foreach (var item in _items) Detach(item);
        _items.Clear();
        Changed();
    }

    public bool Contains(T item) => _items.Contains(item);
    public void CopyTo(T[] array, int arrayIndex) => _items.CopyTo(array, arrayIndex);
    public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();
    public int IndexOf(T item) => _items.IndexOf(item);

    public void Insert(int index, T item)
    {
        _items.Insert(index, item);
        Attach(item);
        Changed();
    }

    public bool Remove(T item)
    {
        var removed = _items.Remove(item);
        if (removed)
        {
            Detach(item);
            Changed();
        }
        return removed;
    }

    public void RemoveAt(int index)
    {
        var item = _items[index];
        _items.RemoveAt(index);
        Detach(item);
        Changed();
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => _items.GetEnumerator();
}
