using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Borrowed explicit nodes with logical ownership and reference-identity membership.</summary>
public sealed class DrawingTreeViewItemCollection : Collection<IDrawingElement>, IDrawingElementCollection, INotifyCollectionChanged
{
    private readonly DrawingElement _owner;
    public event NotifyCollectionChangedEventHandler? CollectionChanged;
    internal DrawingTreeViewItemCollection(DrawingElement owner) => _owner = owner;
    protected override void InsertItem(int index, IDrawingElement item)
    {
        if (index < 0 || index > Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (item is not DrawingTreeViewItem) throw new ArgumentException("Tree Items accepts DrawingTreeViewItem nodes.", nameof(item));
        _owner.LogicalOnlyChildren.Add(item);
        try { base.InsertItem(index, item); item.Disposed += ItemDisposed; }
        catch { _owner.LogicalOnlyChildren.Remove(item); throw; }
        ((DrawingTreeViewItem)item).UpdateLevel();
        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item, index));
    }
    protected override void RemoveItem(int index)
    {
        var old = this[index]; old.Disposed -= ItemDisposed;
        base.RemoveItem(index); _owner.LogicalOnlyChildren.Remove(old);
        ((DrawingTreeViewItem)old).UpdateLevel();
        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, old, index));
    }
    protected override void SetItem(int index, IDrawingElement item)
    {
        if (ReferenceEquals(this[index], item)) return;
        if (item is not DrawingTreeViewItem) throw new ArgumentException("Tree Items accepts DrawingTreeViewItem nodes.", nameof(item));
        var old = this[index]; _owner.LogicalOnlyChildren.Add(item);
        old.Disposed -= ItemDisposed; _owner.LogicalOnlyChildren.Remove(old);
        base.SetItem(index, item); item.Disposed += ItemDisposed;
        ((DrawingTreeViewItem)old).UpdateLevel(); ((DrawingTreeViewItem)item).UpdateLevel();
        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, item, old, index));
    }
    protected override void ClearItems()
    {
        foreach (var item in this.ToArray()) { item.Disposed -= ItemDisposed; _owner.LogicalOnlyChildren.Remove(item); ((DrawingTreeViewItem)item).UpdateLevel(); }
        base.ClearItems(); CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
    private void ItemDisposed(object? sender, EventArgs e) { if (sender is IDrawingElement item) Remove(item); }
}
