using System.Collections;
using System.Collections.Specialized;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Stacked item realization. Indexed collection changes preserve unaffected containers.</summary>
[DrawingPseudoClasses("empty", "singleitem")]
public partial class DrawingItemsControl : DrawingStack, IDrawingItemsControl
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingItemsControl);
    public override Type? ChildClipStateOwner => typeof(DrawingItemsControl);
    /// <summary>:empty / :singleitem. Counts only collections; a plain sequence is probed for at most two items.</summary>
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        var bucket = ItemCountBucket();
        if (bucket == 0) yield return "empty"; else if (bucket == 1) yield return "singleitem";
    }
    private int _publishedCountBucket; // no source: empty
    /// <summary>0, 1 or 2 (two or more items).</summary>
    private int ItemCountBucket() => Math.Min(2, SourceItems switch
    {
        null => 0,
        System.Collections.ICollection collection => collection.Count,
        System.Collections.IEnumerable sequence => ProbeCount(sequence),
    });
    /// <summary>Re-matches styles only when :empty / :singleitem actually changes, so ordinary collection
    /// churn and virtualization do not add style work or scene notifications.</summary>
    private void PublishItemCountState()
    {
        var bucket = ItemCountBucket();
        if (bucket == _publishedCountBucket) return;
        _publishedCountBucket = bucket;
        NotifyStyleChanged();
    }
    private static int ProbeCount(System.Collections.IEnumerable sequence)
    {
        var count = 0;
        foreach (var _ in sequence) if (++count == 2) break;
        return count;
    }
    public static readonly BindableProperty<DrawingItemsControl, IEnumerable?> ItemsSourceProperty =
        BindableProperty<DrawingItemsControl, IEnumerable?>.Create(
            nameof(ItemsSource), defaultValue: null, validateValue: ValidateItemsSource,
            propertyChanged: (control, _, _) => control.ChangeSource(),
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingItemsControl, IDrawingDataTemplate?> ItemTemplateProperty =
        BindableProperty<DrawingItemsControl, IDrawingDataTemplate?>.Create(
            nameof(ItemTemplate), defaultValue: null,
            propertyChanging: static (owner, _, value) => DrawingItemsControl.CheckProjection(value, owner.DisplayMemberBinding),
            propertyChanged: (control, _, _) => control.RefreshItems(),
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingItemsControl, IDrawingItemsPanelTemplate?> ItemsPanelProperty =
        BindableProperty<DrawingItemsControl, IDrawingItemsPanelTemplate?>.Create(nameof(ItemsPanel), null,
            propertyChanged: (control, _, _) => control.ChangeItemsPanel(), options: BindablePropertyOptions.AffectsMeasure);

    private readonly DrawingDataTemplateObserver _templates;
    private readonly IDrawingDataTemplate _defaultDataTemplate = new DrawingDataTemplate(item =>
        new DrawingTextBlock { Text = item?.ToString() ?? "", Theme = null });
    protected virtual IDrawingElement DataTemplateScope => this;
    protected virtual IDrawingDataTemplate DefaultDataTemplate => _defaultDataTemplate;
    public DrawingItemsControl() : base(DrawingChildRelationship.Visual)
    {
        _templates = new DrawingDataTemplateObserver(this, RefreshTemplateSelection);
    }
    private (IDrawingDataTemplate Identity, IDrawingDataTemplate Factory, IDrawingElement Scope) SelectItemTemplate(object? item)
    {
        var scope = DataTemplateScope;
        var template = DrawingTree.FindDataTemplate(scope, item, EffectiveItemTemplate);
        if (template is null)
        {
            var fallback = DefaultDataTemplate;
            return (fallback, fallback, scope);
        }
        return (template, new DrawingDataTemplate(data => template is DrawingDataTemplate { LayoutPlan: not null } planned
            ? DrawingDataTemplateLayoutRuntime.Create(planned, data, scope)
            : DrawingTree.CreateDataTemplate(template, data, scope)), scope);
    }

    private void RefreshTemplateSelection()
    {
        if (IsDisposed) return;
        if (_rebuilding) { _dirty = true; return; }
        // A template Match implementation can synchronously change the source or
        // scope. Use the same update guard as realization, then process that change.
        _rebuilding = true;
        _dirty = false;
        var changed = false;
        try
        {
            var scope = DataTemplateScope;
            foreach (var container in _containers.ToArray())
            {
                if (IsDisposed) return;
                var template = DrawingTree.FindDataTemplate(scope, container.Item, EffectiveItemTemplate) ?? DefaultDataTemplate;
                if (!ReferenceEquals(template, container.SelectedDataTemplate) ||
                    !ReferenceEquals(scope, container.SelectedDataTemplateScope))
                { changed = true; break; }
            }
        }
        finally { _rebuilding = false; }
        // Existing generated descendants still receive inheritance/ancestry and
        // live bindings. Only a different selected factory/scope needs new objects.
        if (changed || _dirty) RefreshItems();
    }
    private IDrawingContainer? _itemsPanel;
    private readonly List<IDrawingContainer> _ownedPanels = new();
    private bool _panelPending;
    private bool _panelChanged;
    private DrawingElementCollection ItemChildren => (DrawingElementCollection?)_itemsPanel?.Children ?? Children;
    public IDrawingContainer? ItemsPanelRoot => _itemsPanel;
    public IDrawingItemsPanelTemplate? ItemsPanel { get => GetValue(ItemsPanelProperty); set => SetValue(ItemsPanelProperty, value); }

    private INotifyCollectionChanged? _observedSource;
    private IDisposable? _sourceSubscription;
    private readonly List<DrawingItemContainer> _containers = new();
    private IReadOnlyList<DrawingItemContainer>? _containerView;
    private readonly Queue<DrawingItemContainer> _recycled = new();
    private int _containerRecycleLimit;
    private bool _rebuilding, _dirty;
    /// <summary>Containers and their source indexes are not yet a committed layout snapshot.</summary>
    protected bool IsUpdatingItems => _rebuilding || _panelPending || _panelChanged;
    private int _realizationStart, _realizationCount = int.MaxValue;

    public IEnumerable? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public IDrawingDataTemplate? ItemTemplate { get => GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }
    public IReadOnlyList<DrawingItemContainer> ItemContainers => _containerView ??= _containers.AsReadOnly();
    public int RealizationStart => _realizationStart;
    public int RealizationCount => _realizationCount;
    /// <summary>Maximum inactive containers. Opt-in recycling templates retain their trees;
    /// ordinary templates retain shells only. Zero preserves immediate disposal.</summary>
    public int ContainerRecycleLimit
    {
        get => _containerRecycleLimit;
        set
        {
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingItemsControl));
            _containerRecycleLimit = value;
            while (_recycled.Count > value) _recycled.Dequeue().Dispose();
        }
    }
    public int RecycledContainerCount => _recycled.Count;
    /// <summary>Optional work counters. Null by default; never updates UI while scrolling.</summary>
    public DrawingItemsRealizationDiagnostics? RealizationDiagnostics { get; set; }

    /// <summary>Realize only this item-index window. The caller manages viewport and scroll extent.</summary>
    public void SetRealizationWindow(int start, int count)
    {
        if (start < 0) throw new ArgumentOutOfRangeException(nameof(start));
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingItemsControl));
        if (_rebuilding) throw new InvalidOperationException("Cannot change the realization window during an item update.");
        if (_realizationIndexes is not null)
        {
            _realizationIndexes = null; _realizationStart = start; _realizationCount = count;
            RefreshItems(); PublishContainerChanges(); OnContainersChanged(); return;
        }
        if (start == _realizationStart && count == _realizationCount) return;

        using var timing = RenderPerformanceDiagnostics.Begin("Items.Realize", nameof(DrawingItemsControl));
        using var update = BeginSceneUpdate();
        _rebuilding = true;
        _dirty = false;
        try
        {
            var nextItems = ReadWindow(start, count);
            var oldStart = (long)_realizationStart;
            var oldEnd = oldStart + _containers.Count;
            var newStart = (long)start;
            var newEnd = newStart + nextItems.Length;
            var overlapStart = Math.Max(oldStart, newStart);
            var overlapEnd = Math.Min(oldEnd, newEnd);
            var overlap = overlapEnd > overlapStart;
            if (overlap)
                for (var index = overlapStart; index < overlapEnd; index++)
                    if (!SameItem(_containers[(int)(index - oldStart)].Item, nextItems[(int)(index - newStart)]))
                    { overlap = false; break; }

            var oldPrefix = overlap ? (int)(overlapStart - oldStart) : _containers.Count;
            var oldSuffix = overlap ? (int)(oldEnd - overlapEnd) : 0;
            var newPrefix = overlap ? (int)(overlapStart - newStart) : nextItems.Length;
            var newSuffix = overlap ? (int)(newEnd - overlapEnd) : 0;
            if (RealizationDiagnostics is { } diagnostics)
            { diagnostics.RealizationUpdates++; diagnostics.RetainedContainers += overlap ? overlapEnd - overlapStart : 0; }
            var pending = Prepare(nextItems.Take(newPrefix).Concat(nextItems.Skip(nextItems.Length - newSuffix)).ToArray());
            var prefix = pending.GetRange(0, newPrefix);
            var suffix = pending.GetRange(prefix.Count, pending.Count - prefix.Count);
            try
            {
                RemoveItems(0, oldPrefix);
                RemoveItems(_containers.Count - oldSuffix, oldSuffix);
                InsertPrepared(0, prefix);
                InsertPrepared(_containers.Count, suffix);
                _realizationStart = start;
                _realizationCount = count;
            }
            catch
            {
                foreach (var container in pending)
                    if (!ItemChildren.Contains(container)) container.Dispose();
                throw;
            }
        }
        finally { _rebuilding = false; }
        if (_dirty) RefreshItems();
        PublishContainerChanges();
        OnContainersChanged();
    }

    private object?[] ReadWindow(int start, int count)
    {
        if (_realizationIndexes is not null && SourceItems is IList sparseSource)
            return _realizationIndexes.Where(index => index < sparseSource.Count).Select(index => sparseSource[index]).ToArray();
        if (SourceItems is IList indexed)
        {
            if (start >= indexed.Count) return Array.Empty<object?>();
            var result = new object?[Math.Min(count, indexed.Count - start)];
            for (var index = 0; index < result.Length; index++) result[index] = indexed[start + index];
            return result;
        }
        return SourceItems?.Cast<object?>().Skip(start).Take(count).ToArray() ?? Array.Empty<object?>();
    }

    private static bool SameItem(object? left, object? right)
        => ReferenceEquals(left, right) ||
            (left is not null && right is not null && left.GetType().IsValueType && left.Equals(right));

    private void ChangeSource()
    {
        using var update = BeginSceneUpdate();
        BeforeItemsSourceReplacement();
        RefreshItems();
        var current = SourceItems as INotifyCollectionChanged;
        if (!ReferenceEquals(current, _observedSource))
        {
            _sourceSubscription?.Dispose(); _sourceSubscription = null;
            _observedSource = current;
            if (current is not null) _sourceSubscription = new DrawingWeakCollectionSubscription<DrawingItemsControl>(current, this, static (owner, sender, args) => owner.SourceChanged(sender, args));
        }
        OnItemsChanged();
        PublishItemCountState();
    }

    private void SourceChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (IsDisposed || !ReferenceEquals(sender, _observedSource) ||
            !ReferenceEquals(sender, SourceItems)) return;
        BeforeItemsSourceChange(e);
        if (_rebuilding) { _dirty = true; return; }
        using var update = BeginSceneUpdate();
        _rebuilding = true;
        _dirty = false;
        try { _dirty |= !ApplyChange(e); }
        finally { _rebuilding = false; }
        if (_dirty) RefreshItems();
        PublishContainerChanges();
        OnItemsChanged();
        PublishItemCountState();
    }

    internal virtual void BeforeItemsSourceReplacement() { }
    internal virtual void BeforeItemsSourceChange(NotifyCollectionChangedEventArgs change) { }
    /// <summary>Called after a source replacement or collection notification has updated containers.</summary>
    protected virtual void OnItemsChanged() { }
    /// <summary>Called after realization/rebuild, also when the source itself did not change.</summary>
    protected virtual void OnContainersChanged() { }
    /// <summary>Called after panel moves complete, outside the container update guard.</summary>
    protected virtual void OnItemsPanelChanged() { }
    private void NotifyItemsPanelChanged()
    { if (_panelChanged) { _panelChanged = false; OnItemsPanelChanged(); } }
    protected virtual DrawingItemContainer CreateContainer(object? item, IDrawingDataTemplate template)
        => new(item, template);

    // A selector can realize the new viewport before the presentation facade
    // forwards the same append. Keep those rows rather than tearing them down
    // again. SourceChanged still publishes count, selection and viewport changes.
    private bool IsRealizedAppend(NotifyCollectionChangedEventArgs change)
    {
        if (change.Action != NotifyCollectionChangedAction.Add || change.NewItems is not { Count: > 0 } added ||
            change.NewStartingIndex < 0 || _realizationIndexes is not null ||
            SourceItems is not DrawingReadOnlyPresentationItems source ||
            change.NewStartingIndex != source.Count - added.Count ||
            _containers.Count != Math.Min(_realizationCount, Math.Max(0, source.Count - _realizationStart)))
            return false;

        for (int i = 0; i < _containers.Count; i++)
            if (!SameItem(_containers[i].Item, source[_realizationStart + i])) return false;
        return true;
    }

    private bool ApplyChange(NotifyCollectionChangedEventArgs e)
    {
        if (_realizationStart != 0 || _realizationCount != int.MaxValue)
            return IsRealizedAppend(e);
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                if (e.NewItems is null || e.NewStartingIndex < 0 || e.NewStartingIndex > _containers.Count)
                    return false;
                InsertItems(e.NewStartingIndex, e.NewItems.Cast<object?>().ToArray());
                return true;
            case NotifyCollectionChangedAction.Remove:
                if (e.OldItems is null || e.OldStartingIndex < 0 ||
                    e.OldStartingIndex + e.OldItems.Count > _containers.Count) return false;
                RemoveItems(e.OldStartingIndex, e.OldItems.Count);
                return true;
            case NotifyCollectionChangedAction.Replace:
                if (e.OldItems is null || e.NewItems is null || e.OldStartingIndex < 0 ||
                    e.OldStartingIndex + e.OldItems.Count > _containers.Count ||
                    e.NewStartingIndex != e.OldStartingIndex) return false;
                ReplaceItems(e.OldStartingIndex, e.OldItems.Count, e.NewItems.Cast<object?>().ToArray());
                return true;
            case NotifyCollectionChangedAction.Move:
                var count = e.OldItems?.Count ?? 0;
                if (count == 0 || e.NewItems?.Count != count || e.OldStartingIndex < 0 ||
                    e.OldStartingIndex + count > _containers.Count || e.NewStartingIndex < 0 ||
                    e.NewStartingIndex + count > _containers.Count) return false;
                MoveRange(e.OldStartingIndex, e.NewStartingIndex, count);
                return true;
            default:
                return false;
        }
    }

    private List<DrawingItemContainer> Prepare(object?[] items)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Items.Prepare", nameof(DrawingItemsControl));
        var prepared = new List<DrawingItemContainer>();
        try
        {
            foreach (var item in items)
            {
                var selection = SelectItemTemplate(item);
                DrawingItemContainer container;
                if (_recycled.Count == 0)
                {
                    container = CreateContainer(item, selection.Factory);
                    if (ItemContainerTheme is { } containerTheme && container.Theme is null) container.Theme = containerTheme;
                    if (RealizationDiagnostics is { } diagnostics) diagnostics.CreatedContainers++;
                }
                else
                {
                    container = _recycled.Dequeue();
                    container.RecyclingTemplate = ReferenceEquals(container.RetainedTemplateScope, selection.Scope)
                        ? selection.Identity as IDrawingRecyclingDataTemplate : null;
                    try { container.Activate(item, selection.Factory); }
                    catch { container.Dispose(); throw; }
                    if (RealizationDiagnostics is { } diagnostics) diagnostics.ReusedContainers++;
                }
                container.SelectedDataTemplate = selection.Identity;
                container.SelectedDataTemplateScope = selection.Scope;
                container.RecyclingTemplate = selection.Identity as IDrawingRecyclingDataTemplate;
                prepared.Add(container);
            }
            return prepared;
        }
        catch
        {
            foreach (var container in prepared) container.Dispose();
            throw;
        }
    }

    private void InsertPrepared(int index, List<DrawingItemContainer> prepared)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Items.Attach", nameof(DrawingItemsControl));
        // Resolve themes once at final logical + visual ancestry, before callers
        // measure. Tree, binding, resource and focus callbacks remain synchronous.
        using var styles = prepared.Count == 0 ? null : DrawingStyles.BeginUpdate();
        try
        {
            for (var offset = 0; offset < prepared.Count; offset++)
            {
                var container = prepared[offset];
                _containers.Insert(index + offset, container);
                try
                {
                    LogicalOnlyChildren.Insert(index + offset, container);
                    ItemChildren.Insert(index + offset, container);
                    if (RealizationDiagnostics is { } diagnostics) diagnostics.AttachedContainers++;
                }
                finally
                {
                    if (!ItemChildren.Contains(container))
                    { LogicalOnlyChildren.Remove(container); _containers.Remove(container); }
                }
            }
        }
        catch
        {
            foreach (var container in prepared)
                if (!ItemChildren.Contains(container)) container.Dispose();
            throw;
        }
    }

    private void InsertItems(int index, object?[] items) => InsertPrepared(index, Prepare(items));

    private void RemoveItems(int index, int count)
        => RemovePrepared(_containers.GetRange(index, count), index);

    private void RemovePrepared(List<DrawingItemContainer> removed, int index = 0)
    {
        if (removed.Count == 0) return;
        using var timing = RenderPerformanceDiagnostics.Begin("Items.Retire", nameof(DrawingItemsControl));
        var batch = new DrawingNotificationBatch();
        List<DrawingItemContainer>? retiring = null;
        // One exit set (including disjoint spatial groups) is one transaction, not one full
        // scope reconciliation per row. Ownership callbacks remain synchronous;
        // inspect recycling eligibility only after the final detach cascade.
        var styles = DrawingStyles.BeginUpdate();
        try
        {
            foreach (var container in removed)
            {
                var currentIndex = index < _containers.Count && ReferenceEquals(_containers[index], container)
                    ? index : _containers.IndexOf(container);
                if (currentIndex < 0) continue;
                batch.Run(() => PublishContainerClearing(container));
                batch.Run(() => HandoffRetiringRowFocus(container));
                _containers.RemoveAt(currentIndex);
                // A discarded owned container has no detached lifetime. Retire it
                // while its resource/inheritance scope is still intact, so removal
                // cannot rebuild its template against a temporary empty scope.
                var discarded = _containerRecycleLimit == 0;
                if (discarded) batch.Run(container.Dispose);
                batch.Run(() => ItemChildren.Remove(container));
                if (ItemChildren.Contains(container))
                { _containers.Insert(currentIndex, container); continue; }
                if (RealizationDiagnostics is { } diagnostics) diagnostics.DetachedContainers++;
                batch.Run(() => LogicalOnlyChildren.Remove(container));
                if (!discarded) (retiring ??= new List<DrawingItemContainer>(removed.Count)).Add(container);
            }
        }
        finally { batch.Run(styles.Dispose); }
        // Enclosing caller batches can still defer the flush; CanRecycle then
        // conservatively rejects stale attached contributions as before.
        if (retiring is not null)
            foreach (var container in retiring) batch.Run(() => Retire(container));
        batch.ThrowIfAny();
    }

    private void HandoffRetiringRowFocus(DrawingItemContainer container)
    {
        if (ContainerEventOwner is not { IsDisposed: false } list ||
            DrawingTree.GetVisualRoot(list) is not DrawingScene { IsFocused: true } scene ||
            !DrawingInputOwnership.IsWithinIncludingPopups(scene.FocusedElement, container)) return;
        var owner = DrawingTree.ResolveSource(list, DrawingSourceReference.TemplatedParent) as DrawingTreeView;
        scene.RequestFocusWithoutReveal(owner ?? (DrawingControl)list);
    }

    private void Retire(DrawingItemContainer container)
    {
        if (AlternationCount > 0) UpdateAlternation(container, 0, 0);
        if (_recycled.Count >= _containerRecycleLimit || !container.CanRecycle)
        { container.Dispose(); return; }
        try
        {
            container.Deactivate();
            _recycled.Enqueue(container);
        }
        catch
        {
            container.Dispose();
            throw;
        }
    }

    private void ReplaceItems(int index, int count, object?[] items)
    {
        var prepared = Prepare(items);
        try { RemoveItems(index, count); }
        catch
        {
            foreach (var container in prepared) container.Dispose();
            throw;
        }
        InsertPrepared(index, prepared);
    }

    private void MoveItem(int oldIndex, int newIndex)
    {
        if (oldIndex == newIndex) return;
        var container = _containers[oldIndex];
        _containers.RemoveAt(oldIndex);
        _containers.Insert(newIndex, container);
        try
        {
            var changes = new DrawingNotificationBatch();
            changes.Run(() => DrawingTree.MoveVisual(container, ItemChildren, newIndex));
            if (ItemChildren.IndexOf(container) == newIndex)
                changes.Run(() => DrawingTree.MoveLogical(container, LogicalOnlyChildren, newIndex));
            changes.ThrowIfAny();
        }
        finally
        {
            if (ItemChildren.IndexOf(container) != newIndex)
            {
                _containers.RemoveAt(newIndex);
                _containers.Insert(oldIndex, container);
            }
        }
    }

    private void MoveRange(int oldIndex, int newIndex, int count)
    {
        if (oldIndex == newIndex) return;
        var moved = _containers.GetRange(oldIndex, count);
        var batch = new DrawingNotificationBatch();
        if (newIndex < oldIndex)
        {
            for (var offset = 0; offset < count; offset++)
            {
                var container = moved[offset];
                var destination = newIndex + offset;
                batch.Run(() => MoveItem(_containers.IndexOf(container), destination));
            }
        }
        else
        {
            for (var offset = count - 1; offset >= 0; offset--)
            {
                var container = moved[offset];
                var destination = newIndex + offset;
                batch.Run(() => MoveItem(_containers.IndexOf(container), destination));
            }
        }
        batch.ThrowIfAny();
    }

    /// <summary>Recreate the realized containers; call explicitly for sources without change notification.</summary>
    public void RefreshItems()
    {
        if (IsDisposed) return;
        if (_rebuilding) { _dirty = true; return; }
        using var update = BeginSceneUpdate();
        using var styles = DrawingStyles.BeginUpdate();
        _rebuilding = true;
        try
        {
            var passes = 0;
            do
            {
                _dirty = false;
                RebuildOnce();
                if (++passes > 16 && _dirty)
                    throw new InvalidOperationException("Item source did not settle after 16 rebuilds.");
            } while (_dirty && !IsDisposed);
        }
        finally { _rebuilding = false; }
        NotifyItemsPanelChanged();
        PublishContainerChanges();
        OnContainersChanged();
    }

    private void RebuildOnce()
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Items.Rebuild", nameof(DrawingItemsControl));
        if (RealizationDiagnostics is { } diagnostics) diagnostics.RealizationUpdates++;
        if (_panelPending) ChangeItemsPanelCore();
        var items = ReadWindow(_realizationStart, _realizationCount);
        var prepared = Prepare(items);

        var teardown = new DrawingNotificationBatch();
        foreach (var container in _containers.ToArray())
        {
            teardown.Run(() => HandoffRetiringRowFocus(container));
            var discarded = _containerRecycleLimit == 0;
            if (discarded) teardown.Run(container.Dispose);
            teardown.Run(() => ItemChildren.Remove(container));
            if (!ItemChildren.Contains(container) && RealizationDiagnostics is { } detached) detached.DetachedContainers++;
            teardown.Run(() => LogicalOnlyChildren.Remove(container));
            if (!discarded) teardown.Run(() => Retire(container));
        }
        _containers.Clear();
        foreach (var container in prepared)
        {
            _containers.Add(container);
            teardown.Run(() => LogicalOnlyChildren.Add(container));
            teardown.Run(() => ItemChildren.Add(container));
            if (ItemChildren.Contains(container) && RealizationDiagnostics is { } attached) attached.AttachedContainers++;
        }
        teardown.ThrowIfAny();
    }

    protected override void OnDispose()
    {
        DisposeDeclaredItems();
        _templates.Dispose();
        _sourceSubscription?.Dispose(); _sourceSubscription = null;
        _observedSource = null;
        var teardown = new DrawingNotificationBatch();
        foreach (var container in _containers.ToArray()) teardown.Run(container.Dispose);
        foreach (var container in _recycled) teardown.Run(container.Dispose);
        _containers.Clear();
        _recycled.Clear();
        _itemsPanel = null;
        foreach (var panel in _ownedPanels.ToArray()) teardown.Run(panel.Dispose);
        _ownedPanels.Clear();
        try { teardown.ThrowIfAny(); }
        finally { base.OnDispose(); }
    }

    private void ChangeItemsPanel()
    {
        if (IsDisposed) return;
        using var timing = RenderPerformanceDiagnostics.Begin("Items.Panel", nameof(DrawingItemsControl));
        using var update = BeginSceneUpdate();
        _panelPending = true;
        if (_rebuilding) { _dirty = true; return; }
        _rebuilding = true;
        try { ChangeItemsPanelCore(); }
        finally { _rebuilding = false; }
        if (_dirty || _panelPending) RefreshItems();
        NotifyItemsPanelChanged();
        InvalidateMeasure();
    }

    // Keep collection/property callbacks live. Only publish scene invalidation after
    // containers, panel geometry and derived viewport/selection callbacks have settled.
    protected IDisposable? BeginSceneUpdate()
        => DrawingUpdates.Begin(this);

    private void ChangeItemsPanelCore()
    {
        _panelPending = false;
        var next = ItemsPanel?.Create();
        if (next is not null && (next.IsDisposed || next.VisualParent is not null || next.LogicalParent is not null ||
            next.TemplatedParent is not null || next is IDrawingRoot || next.Children.Count != 0 ||
            _ownedPanels.Any(panel => ReferenceEquals(panel, next))))
            throw new InvalidOperationException("ItemsPanel must produce a fresh empty panel.");
        if (IsDisposed) { next?.Dispose(); return; }
        if (next is not null && next.Children is not DrawingElementCollection)
        { next.Dispose(); throw new InvalidOperationException("ItemsPanel requires a DrawingElementCollection for atomic visual moves."); }
        if (next is IDrawingVirtualizingPanel && this is not DrawingVirtualizingItemsControl)
        { next.Dispose(); throw new InvalidOperationException("A virtualizing panel requires DrawingVirtualizingItemsControl or a ListBox viewport."); }
        ((DrawingElementCollection?)next?.Children)?.UseVisualOnly();
        var previous = _itemsPanel;
        var source = ItemChildren;
        if (next is not null) _ownedPanels.Add(next);
        _itemsPanel = next;
        _panelChanged = true;
        var destination = ItemChildren;
        var batch = new DrawingNotificationBatch();
        if (next is not null)
        {
            // A generated panel inherits the template owner's font/theme/resources without becoming a logical item.
            batch.Run(() => DrawingTree.SetTemplatedParent(next, DataTemplateScope));
            batch.Run(() => Children.Add(next));
        }
        foreach (var container in _containers.ToArray())
            if (!container.IsDisposed && source.Contains(container))
                batch.Run(() => DrawingTree.MoveVisual(container, destination, destination.Count));
        if (previous is not null && !IsDisposed)
        {
            batch.Run(() => Children.Remove(previous));
            batch.Run(previous.Dispose);
            if (previous.IsDisposed) _ownedPanels.Remove(previous);
        }
        batch.ThrowIfAny();
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (_itemsPanel is not { } panel) return base.MeasureOverride(constraint);
        panel.Measure(constraint.Width, constraint.Height);
        return panel.DesiredSize;
    }
    protected override void ArrangeOverride(Size size)
    {
        if (_itemsPanel is { } panel) panel.Arrange(new Rect(size));
        else base.ArrangeOverride(size);
    }
}
