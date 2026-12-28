using System.Collections;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Bounded source realization. Indexed notifications do not enumerate the source;
/// matching uses identity queues, including duplicate data occurrences, rather than a quadratic search.</summary>
internal sealed class DrawingToolBarItemsSource : IDisposable
{
    private sealed class Entry(object? data, IDrawingElement element, bool owned, IDrawingDataTemplate? template)
    {
        internal readonly object? Data = data;
        internal readonly IDrawingElement Element = element;
        internal readonly bool Owned = owned;
        internal readonly IDrawingDataTemplate? Template = template;
    }
    private readonly struct Key(object? data, IDrawingDataTemplate? template) : IEquatable<Key>
    {
        private readonly object? _data = data;
        private readonly IDrawingDataTemplate? _template = template;
        public bool Equals(Key other) => ReferenceEquals(_template, other._template) &&
            (ReferenceEquals(_data, other._data) || _data is not null && _data.GetType().IsValueType && _data.Equals(other._data));
        public override bool Equals(object? value) => value is Key other && Equals(other);
        public override int GetHashCode() => (_template is null ? 0 : RuntimeHelpers.GetHashCode(_template)) ^
            (_data is null ? 0 : _data.GetType().IsValueType ? _data.GetHashCode() : RuntimeHelpers.GetHashCode(_data));
    }
    private readonly DrawingToolBar _owner;
    private readonly DrawingDataTemplateObserver _observer;
    private INotifyCollectionChanged? _collection;
    private IDisposable? _sourceSubscription;
    private List<Entry> _entries = new();
    private bool _refreshing, _dirty, _disposed, _snapshotValid;
    internal DrawingToolBarItemsSource(DrawingToolBar owner)
    { _owner = owner; _observer = new(owner, Refresh); }
    internal bool CanAccept(IEnumerable? source) => source is null || _owner.Items.Count == _entries.Count &&
        _entries.All(entry => _owner.Items.Contains(entry.Element));
    internal void SourceChanged()
    {
        _sourceSubscription?.Dispose(); _sourceSubscription = null;
        _collection = _owner.ItemsSource as INotifyCollectionChanged;
        if (_collection is not null) _sourceSubscription = new DrawingWeakCollectionSubscription<DrawingToolBarItemsSource>(_collection, this, static (owner, sender, args) => owner.Changed(sender, args));
        Refresh();
    }
    private void Changed(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, _collection)) return;
        if (_refreshing) { _dirty = true; return; }
        if (!_snapshotValid) { Refresh(); return; }
        // A well-formed indexed change can be applied to the realized data snapshot.
        // Reset and non-indexed changes deliberately fall back to one bounded enumeration.
        var data = _entries.Select(entry => entry.Data).ToList();
        if (!TryChange(data, e)) { Refresh(); return; }
        RefreshCore(data);
    }
    private static bool TryChange(List<object?> data, NotifyCollectionChangedEventArgs e)
    {
        var index = e.NewStartingIndex; var oldIndex = e.OldStartingIndex;
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add when e.NewItems is not null && index >= 0 && index <= data.Count:
                data.InsertRange(index, e.NewItems.Cast<object?>()); return true;
            case NotifyCollectionChangedAction.Remove when e.OldItems is not null && oldIndex >= 0 && oldIndex + e.OldItems.Count <= data.Count:
                data.RemoveRange(oldIndex, e.OldItems.Count); return true;
            case NotifyCollectionChangedAction.Replace when e.NewItems is not null && e.OldItems is not null && index == oldIndex && index >= 0 && index + e.OldItems.Count <= data.Count:
                data.RemoveRange(index, e.OldItems.Count); data.InsertRange(index, e.NewItems.Cast<object?>()); return true;
            case NotifyCollectionChangedAction.Move when e.OldItems is not null && oldIndex >= 0 && oldIndex + e.OldItems.Count <= data.Count && index >= 0 && index <= data.Count - e.OldItems.Count:
                var moved = data.GetRange(oldIndex, e.OldItems.Count);
                data.RemoveRange(oldIndex, moved.Count); data.InsertRange(index, moved); return true;
            default: return false;
        }
    }
    internal void Refresh() => RefreshCore(null);
    private void RefreshCore(List<object?>? data)
    {
        if (_disposed || _owner.IsDisposed) return;
        if (_refreshing) { _dirty = true; return; }
        _refreshing = true;
        try
        {
            var passes = 0;
            do
            {
                _dirty = false; _snapshotValid = false; Reconcile(data); _snapshotValid = true; data = null;
                if (++passes >= 16 && _dirty) throw new InvalidOperationException("ToolBar source did not stabilize.");
            } while (_dirty && !_disposed && !_owner.IsDisposed);
        }
        finally { _refreshing = false; }
    }
    private void Reconcile(List<object?>? data)
    {
        var source = _owner.ItemsSource; var items = _owner.Items;
        items.SourceManaged = source is not null;
        if (source is null && _entries.Count == 0) return; // Authored Items are never replaced by an absent source.
        if (data is null)
        {
            data = new();
            if (source is not null) foreach (var item in source)
            { if (data.Count >= 1024) throw new InvalidOperationException("ToolBar supports at most 1024 source items."); data.Add(item); }
        }
        if (data.Count > 1024) throw new InvalidOperationException("ToolBar supports at most 1024 source items.");
        var reusable = new Dictionary<Key, Queue<Entry>>();
        foreach (var entry in _entries)
        {
            if (entry.Element.IsDisposed) continue;
            var key = new Key(entry.Data, entry.Template);
            if (!reusable.TryGetValue(key, out var queue)) reusable.Add(key, queue = new());
            queue.Enqueue(entry);
        }
        var next = new List<Entry>(data.Count); var created = new List<Entry>();
        var membership = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        var cleanup = new DrawingNotificationBatch();
        try
        {
            foreach (var item in data)
            {
                if (item is IDrawingElement { IsDisposed: true })
                    throw new InvalidOperationException("ToolBar source cannot contain disposed elements.");
                var template = item is IDrawingElement ? null : DrawingTree.FindDataTemplate(_owner, item, _owner.ItemTemplate);
                Entry entry;
                if (reusable.TryGetValue(new(item, template), out var queue) && queue.Count != 0) entry = queue.Dequeue();
                else
                {
                    var element = item as IDrawingElement ?? (template is not null ? DrawingTree.CreateDataTemplate(template, item, _owner) :
                        new DrawingButton { Content = item?.ToString() ?? string.Empty });
                    if (element.IsDisposed || element.VisualParent is not null || element.LogicalParent is not null || element.TemplatedParent is not null || element is IDrawingRoot)
                        throw new InvalidOperationException("ToolBar data templates must return fresh, detached elements; borrowed source nodes must be detached.");
                    entry = new(item, element, item is not IDrawingElement, template);
                    if (entry.Owned) { created.Add(entry); element.DataContext = item; }
                }
                if (!membership.Add(entry.Element)) throw new InvalidOperationException("A source cannot present the same ToolBar element twice.");
                next.Add(entry);
            }
            if (_disposed || _owner.IsDisposed)
            { foreach (var entry in created) cleanup.Run(() => Release(entry)); cleanup.ThrowIfAny(); return; }
        }
        catch (Exception error)
        {
            cleanup.Run(() => throw error);
            foreach (var entry in created) cleanup.Run(() => Release(entry));
            cleanup.ThrowIfAny(); throw;
        }
        var removed = _entries.Where(entry => !membership.Contains(entry.Element)).ToArray();
        using var sceneUpdate = _owner.BeginItemsUpdate();
        items.SourceEditing = true;
        try
        {
            using var update = items.BeginUpdate();
            foreach (var entry in removed) cleanup.Run(() => items.Remove(entry.Element));
            for (var index = 0; index < next.Count && !_disposed && !_owner.IsDisposed; index++)
            {
                var element = next[index].Element;
                if (index < items.Count && ReferenceEquals(items[index], element)) continue;
                var oldIndex = items.IndexOf(element);
                if (oldIndex < 0) items.Insert(index, element);
                else if (oldIndex != index) items.Move(oldIndex, index);
            }
            _entries = next;
        }
        catch (Exception error) { cleanup.Run(() => throw error); }
        finally
        {
            items.SourceEditing = false;
            // A notification can throw after membership commits, or dispose the owner.
            // Keep ownership only for committed nodes and release every other generated tree.
            var candidates = _entries.Concat(next).Concat(removed).Distinct().ToArray();
            var committed = new HashSet<IDrawingElement>(items, DrawingElementIdentityComparer.Instance);
            _entries = candidates.Where(entry => !_disposed && !_owner.IsDisposed && committed.Contains(entry.Element)).ToList();
            var retained = new HashSet<Entry>(_entries);
            foreach (var entry in candidates) if (!retained.Contains(entry)) cleanup.Run(() => Release(entry));
        }
        foreach (var entry in _entries)
            if (entry.Owned && entry.Template is null && entry.Element is DrawingButton button) button.Content = entry.Data?.ToString() ?? string.Empty;
        cleanup.ThrowIfAny();
    }
    private static void Release(Entry entry)
    {
        if (!entry.Owned || entry.Element.IsDisposed) return;
        var cleanup = new DrawingNotificationBatch();
        foreach (var element in DrawingTemplatedControl.EnumerateGeneratedTree(entry.Element).Reverse().ToArray()) cleanup.Run(element.Dispose);
        cleanup.ThrowIfAny();
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _observer.Dispose();
        _sourceSubscription?.Dispose(); _sourceSubscription = null;
        _collection = null;
        var entries = _entries; _entries = new(); var cleanup = new DrawingNotificationBatch();
        _owner.Items.SourceEditing = true;
        try
        {
            using var update = _owner.Items.BeginUpdate();
            foreach (var entry in entries)
            {
                if (!_owner.IsDisposed) cleanup.Run(() => _owner.Items.Remove(entry.Element));
                cleanup.Run(() => Release(entry));
            }
        }
        finally { _owner.Items.SourceEditing = false; _owner.Items.SourceManaged = false; }
        cleanup.ThrowIfAny();
    }
}
