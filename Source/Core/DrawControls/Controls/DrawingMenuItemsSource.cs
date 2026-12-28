using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Bounded, UI-thread menu realization. Explicit source nodes are borrowed; factory/data containers are owned.</summary>
internal sealed class DrawingMenuItemsSource : IDisposable
{
    private sealed class ModelIdentity : IEqualityComparer<INotifyPropertyChanged>
    {
        public bool Equals(INotifyPropertyChanged? left, INotifyPropertyChanged? right) => ReferenceEquals(left, right);
        public int GetHashCode(INotifyPropertyChanged value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
    }
    private sealed class Entry(object? data, IDrawingElement element, bool owned, IDrawingDataTemplate? template)
    {
        internal object? Data { get; } = data;
        internal IDrawingElement Element { get; } = element;
        internal bool Owned { get; } = owned;
        internal IDrawingDataTemplate? Template { get; } = template;
    }
    private readonly DrawingElement _owner;
    private readonly DrawingMenuItemCollection _items;
    private readonly Func<IEnumerable?> _source;
    private readonly Func<IDrawingDataTemplate?> _template;
    private readonly Action _stateChanged;
    private readonly DrawingDataTemplateObserver _observer;
    private INotifyCollectionChanged? _collection;
    private IDisposable? _sourceSubscription;
    private readonly Dictionary<INotifyPropertyChanged, IDisposable> _models = new(new ModelIdentity());
    private List<Entry> _entries = new();
    private bool _refreshing, _dirty, _disposed;
    private bool _hasSourceItems;
    internal bool CanAccept(IEnumerable? source) => source is null || _items.All(item => _entries.Any(entry => ReferenceEquals(entry.Element, item)));
    internal bool HasItems => _items.Count > 0 || _hasSourceItems;
    internal DrawingMenuItemsSource(DrawingElement owner, DrawingMenuItemCollection items, Func<IEnumerable?> source,
        Func<IDrawingDataTemplate?> template, Action? stateChanged = null)
    {
        _owner = owner; _items = items; _source = source; _template = template;
        _stateChanged = stateChanged ?? (() => { });
        _observer = new DrawingDataTemplateObserver(owner, Refresh);
    }
    internal void SourceChanged()
    {
        _sourceSubscription?.Dispose(); _sourceSubscription = null;
        _collection = _source() as INotifyCollectionChanged;
        if (_collection is not null) _sourceSubscription = new DrawingWeakCollectionSubscription<DrawingMenuItemsSource>(_collection, this, static (owner, sender, args) => owner.Changed(sender, args));
        Refresh();
    }
    private void Changed(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_disposed || _owner.IsDisposed) return;
        if (_refreshing) { _dirty = true; return; }
        using var update = DrawingUpdates.Begin(_owner);
        using var styles = DrawingStyles.BeginUpdate();
        _refreshing = true;
        try
        {
            // Template bindings already observe row properties. Only recheck
            // the changed model's template choice and child-source reference;
            // siblings and their subscriptions retain the same source lease.
            foreach (var entry in _entries.Where(entry => ReferenceEquals(entry.Data, sender)).ToArray())
            {
                var template = entry.Data is IDrawingElement ? null : DrawingTree.FindDataTemplate(_owner, entry.Data, _template());
                if (!ReferenceEquals(entry.Template, template)) { _dirty = true; break; }
                UpdateModel(entry);
                if (_disposed || _owner.IsDisposed) return;
            }
        }
        finally { _refreshing = false; }
        if (_dirty) Refresh();
    }
    internal void Refresh()
    {
        if (_disposed || _owner.IsDisposed) return;
        if (_refreshing) { _dirty = true; return; }
        using var update = DrawingUpdates.Begin(_owner);
        using var styles = DrawingStyles.BeginUpdate();
        _refreshing = true;
        try
        {
            var passes = 0;
            do { _dirty = false; Reconcile(); if (++passes > 16 && _dirty) throw new InvalidOperationException("Menu source did not stabilize."); }
            while (_dirty && !_disposed && !_owner.IsDisposed);
        }
        finally { _refreshing = false; }
    }
    private void Reconcile()
    {
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Menu.Source.Reconcile", _owner.GetType().Name);
        var source = _source();
        _items.SourceManaged = source is not null;
        if (source is null && _entries.Count == 0) { _hasSourceItems = false; _stateChanged(); return; }
        // Detached factory nodes must not recursively realize data before their logical path is known.
        if (source is not null && _owner is DrawingMenuItem && DrawingMenuNavigation.Root(_owner) is null)
        {
            var iterator = source.GetEnumerator();
            try { _hasSourceItems = iterator.MoveNext(); }
            finally { (iterator as IDisposable)?.Dispose(); }
            _stateChanged(); return;
        }
        var data = new List<object?>();
        if (source is not null)
            foreach (var item in source)
            { if (data.Count >= 1024) throw new InvalidOperationException("Menu source supports at most 1024 items per level."); data.Add(item); }
        if (data.Count > 0)
        {
            var depth = 0;
            for (var parent = _owner; parent is not null; parent = parent.LogicalParent as DrawingElement)
                if (parent is DrawingMenuItem && ++depth >= DrawingMenuItemCollection.MaximumDepth)
                    throw new InvalidOperationException("Menu hierarchy budget exceeded.");
        }
        var next = new List<Entry>(); var used = new HashSet<Entry>(); var created = new List<Entry>();
        try
        {
            foreach (var item in data)
            {
                if (item is IDrawingElement { IsDisposed: true }) continue;
                var template = item is IDrawingElement ? null : DrawingTree.FindDataTemplate(_owner, item, _template());
                var existing = _entries.FirstOrDefault(entry => !used.Contains(entry) && ReferenceEquals(entry.Data, item) && ReferenceEquals(entry.Template, template));
                if (existing is not null) { used.Add(existing); next.Add(existing); continue; }
                IDrawingElement element; var owned = item is not IDrawingElement;
                if (item is IDrawingElement borrowed)
                {
                    if (borrowed is not (DrawingMenuItem or DrawingSeparator)) throw new ArgumentException("Menu sources accept data, MenuItem or Separator nodes.");
                    element = borrowed;
                }
                else if (template is not null)
                {
                    var content = DrawingTree.CreateDataTemplate(template, item, _owner);
                    if (content.IsDisposed || content.VisualParent is not null || content.LogicalParent is not null || content is IDrawingRoot)
                        throw new InvalidOperationException("Menu data templates must return fresh, detached elements.");
                    element = content;
                    try
                    {
                        if (content is not (DrawingMenuItem or DrawingSeparator)) element = new DrawingMenuItem { Header = content };
                        element.DataContext = item;
                    }
                    catch (Exception error)
                    {
                        var failed = new DrawingNotificationBatch(); failed.Run(() => throw error);
                        failed.Run(() => Release(new Entry(item, element, true, template))); failed.ThrowIfAny(); throw;
                    }
                }
                else element = new DrawingMenuItem { Header = item?.ToString() ?? string.Empty, DataContext = item };
                var entry = new Entry(item, element, owned, template);
                if (next.Any(candidate => ReferenceEquals(candidate.Element, element)))
                    throw new InvalidOperationException("A source cannot present the same menu node twice.");
                next.Add(entry); if (owned) created.Add(entry);
            }
        }
        catch (Exception error)
        {
            var failed = new DrawingNotificationBatch(); failed.Run(() => throw error);
            foreach (var entry in created) failed.Run(() => Release(entry));
            failed.ThrowIfAny(); throw;
        }
        var removed = _entries.Where(entry => !next.Any(candidate => ReferenceEquals(candidate.Element, entry.Element))).ToArray();
        _items.SourceEditing = true;
        var cleanup = new DrawingNotificationBatch();
        try
        {
            // Retire owned controls while their resource/template ancestry is intact.
            // Withdrawing ancestry first rebuilds fallback content that is about to be discarded.
            foreach (var entry in removed)
            {
                cleanup.Run(() => Release(entry));
                if (_items.Contains(entry.Element)) cleanup.Run(() => _items.Remove(entry.Element));
            }
            for (var index = 0; index < next.Count; index++)
            {
                var element = next[index].Element;
                if (!_items.Contains(element)) _items.Insert(index, element);
                else if (_items.IndexOf(element) != index) _items.Move(_items.IndexOf(element), index);
            }
            _entries = next;
        }
        catch (Exception error)
        {
            // Retain cleanup ownership of committed nodes if a membership notification throws.
            _entries = _entries.Concat(next).Where(entry => _items.Contains(entry.Element)).Distinct().ToList();
            foreach (var entry in created) if (!_items.Contains(entry.Element)) cleanup.Run(() => Release(entry));
            cleanup.Run(() => throw error);
        }
        finally { _items.SourceEditing = false; foreach (var entry in removed) cleanup.Run(() => Release(entry)); }
        cleanup.ThrowIfAny();
        foreach (var subscription in _models.Values) subscription.Dispose(); _models.Clear();
        foreach (var model in data.OfType<INotifyPropertyChanged>())
            if (!_models.ContainsKey(model)) _models.Add(model, new DrawingWeakPropertySubscription<DrawingMenuItemsSource>(model, this, static (owner, sender, args, _) => owner.ModelChanged(sender, args)));
        _hasSourceItems = false;
        foreach (var entry in next) UpdateModel(entry);
        _stateChanged(); cleanup.ThrowIfAny();
    }
    private static void UpdateModel(Entry entry)
    {
        if (!entry.Owned || entry.Element is not DrawingMenuItem { IsDisposed: false } menu) return;
        if (entry.Template is IDrawingTreeDataTemplate tree)
        { menu.ItemTemplate = tree; menu.ItemsSource = tree.GetChildren(entry.Data); }
        else if (entry.Template is null) menu.Header = entry.Data?.ToString() ?? string.Empty;
    }
    private static void Release(Entry entry)
    {
        if (!entry.Owned) return;
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Menu.Source.Retire", entry.Element.GetType().Name);
        DrawingTemplatedControl.DisposeGeneratedContent(entry.Element);
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _observer.Dispose();
        using var update = DrawingUpdates.Begin(_owner);
        using var styles = DrawingStyles.BeginUpdate();
        _sourceSubscription?.Dispose(); _sourceSubscription = null;
        foreach (var subscription in _models.Values) subscription.Dispose(); _models.Clear();
        var entries = _entries; _entries = new(); _items.SourceEditing = true;
        var cleanup = new DrawingNotificationBatch();
        try
        {
            foreach (var entry in entries)
            {
                cleanup.Run(() => Release(entry));
                if (_items.Contains(entry.Element)) cleanup.Run(() => _items.Remove(entry.Element));
            }
        }
        finally { _items.SourceEditing = false; _items.SourceManaged = false; }
        cleanup.ThrowIfAny();
    }
}
