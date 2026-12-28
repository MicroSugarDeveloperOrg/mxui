using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless tree. Hierarchy and logical selection remain owner-managed;
/// an active template presenter realizes the expanded projection.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Items))]
[DrawingTemplateContract]
[DrawingTemplatePart("PART_ItemsPresenter", typeof(IDrawingTreeViewPresenter), DrawingTemplatePartRequirement.Required, CompatibleType = typeof(DrawingListBox))]
public partial class DrawingTreeView : DrawingTemplatedControl, IDrawingTreeView, IDrawingTreeInteraction, IDrawingAsyncTree
{
    private readonly Dictionary<INotifyCollectionChanged, IDisposable> _collectionSubscriptions = new();
    private readonly Dictionary<INotifyCollectionChanged, IDisposable> _pathSubscriptions = new();
    private readonly Dictionary<INotifyPropertyChanged, IDisposable> _modelSubscriptions = new();
    private readonly Dictionary<DrawingTreeViewItem, IDisposable> _nodeSubscriptions = new();
    public static readonly BindableProperty<DrawingTreeView, IEnumerable?> ItemsSourceProperty =
        BindableProperty<DrawingTreeView, IEnumerable?>.Create(nameof(ItemsSource), null, propertyChanged: static (tree, _, _) => { tree.ResetLoads(); tree.RefreshItems(); });
    public static readonly BindableProperty<DrawingTreeView, IDrawingDataTemplate?> ItemTemplateProperty =
        BindableProperty<DrawingTreeView, IDrawingDataTemplate?>.Create(nameof(ItemTemplate), null,
            propertyChanging: static (owner, _, value) => DrawingItemsControl.CheckProjection(value, owner.DisplayMemberBinding), propertyChanged: static (tree, _, _) => tree.RefreshItems());
    public static readonly BindableProperty<DrawingTreeView, object?> SelectedItemProperty =
        BindableProperty<DrawingTreeView, object?>.Create(nameof(SelectedItem), null,
            propertyChanged: static (tree, _, _) => { tree.PrimarySelectionChanged(); tree.UpdateSelectionPath(); tree.SynchronizeSelection(); tree.ScrollSelectedItemIntoView(); tree.SelectionChanged?.Invoke(tree, EventArgs.Empty); }, defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty<DrawingTreeView, double> ItemExtentProperty =
        BindableProperty<DrawingTreeView, double>.Create(nameof(ItemExtent), 32d, validateValue: static (_, value) => DrawingRangeBase.Positive(value),
            propertyChanged: static (tree, _, _) => tree._presenter?.Synchronize());
    public IEnumerable? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public IDrawingDataTemplate? ItemTemplate { get => GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }
    public object? SelectedItem { get => GetValue(SelectedItemProperty); set => SetValue(SelectedItemProperty, value); }
    public double ItemExtent { get => GetValue(ItemExtentProperty); set => SetValue(ItemExtentProperty, value); }
    public static readonly BindableProperty<DrawingTreeView, Func<object?, bool>?> ItemEnabledSelectorProperty =
        BindableProperty<DrawingTreeView, Func<object?, bool>?>.Create(nameof(ItemEnabledSelector), null,
            propertyChanged: static (tree, _, _) => tree.RefreshItems());
    /// <summary>Static typed projection for ordinary model enablement. A disabled ancestor disables its descendants.</summary>
    public Func<object?, bool>? ItemEnabledSelector { get => GetValue(ItemEnabledSelectorProperty); set => SetValue(ItemEnabledSelectorProperty, value); }
    public DrawingTreeViewItemCollection Items { get; }
    public event EventHandler? SelectionChanged;
    /// <summary>Optional lazy hierarchy hint; queried without starting I/O.</summary>
    public Func<object?, bool>? HasChildrenSelector { get; set; }
    /// <summary>Optional child projection, including for explicit tree nodes. It must not start I/O.</summary>
    public Func<object?, IEnumerable?>? ChildrenSelector { get; set; }
    public event EventHandler<DrawingTreeExpansionEventArgs>? ItemExpanded;
    public int VisibleItemCount => _rows.Count;
    private List<Row> _rows = new();
    private Row? _selectedPath;
    private Row? _keyboardRow;
    private ConditionalWeakTable<object, ExpandedState> _expanded = new();
    private readonly HashSet<INotifyCollectionChanged> _collections = new();
    private readonly HashSet<INotifyCollectionChanged> _pathCollections = new();
    private readonly HashSet<DrawingTreeViewItem> _nodes = new();
    private readonly HashSet<INotifyPropertyChanged> _models = new();
    private IDrawingElement? _presentationPart;
    private bool _rebuilding, _pending, _synchronizing;
    static DrawingTreeView()
    {
        DrawingScrollViewer.HorizontalScrollBarVisibilityProperty.OverrideMetadata<DrawingTreeView, ScrollBarVisibility>(ScrollBarVisibility.Auto);
        SelectionKeyBindings.Register<DrawingTreeView>(new SelectionKeyBindings.Entry[]
        {
            new(Key.Left, DrawingListBox.MoveLeftCommand, SelectionKeyBindings.Standard),
            new(Key.Right, DrawingListBox.MoveRightCommand, SelectionKeyBindings.Standard),
            new(Key.Down, DrawingListBox.MoveDownCommand, SelectionKeyBindings.Standard),
            new(Key.Up, DrawingListBox.MoveUpCommand, SelectionKeyBindings.Standard),
            new(Key.Home, DrawingListBox.MoveFirstCommand, SelectionKeyBindings.Standard),
            new(Key.End, DrawingListBox.MoveLastCommand, SelectionKeyBindings.Standard),
            new(Key.PageUp, DrawingListBox.PageUpCommand, SelectionKeyBindings.Standard),
            new(Key.PageDown, DrawingListBox.PageDownCommand, SelectionKeyBindings.Standard),
            new(Key.Space, DrawingListBox.SelectCurrentCommand),
            new(Key.A, DrawingListBox.SelectAllCommand, GestureModifiers.Shift, GestureModifiers.Primary),
            new(Key.Enter, DrawingListBox.AcceptCommand, SelectionKeyBindings.Standard),
        }, static (tree, key, _) => tree.OnNavigationKeyDown(key),
            static (tree, target, _, _) => DrawingInputOwnership.BelongsTo(target, tree) ||
                tree._presentationPart is not null && DrawingInputOwnership.BelongsTo(target, tree._presentationPart) ||
                tree.BelongsToTreeRow(target));
    }
    private readonly IDisposable _press, _contact;
    public DrawingTreeView()
    {
        Focusable = true;
        Items = new(this); Items.CollectionChanged += SourceChanged;
        _press = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (sender, args) =>
        {
            if (!DrawingInputRoutedEvents.IsContactPointer(args.Pointer.Device)) SelectPointerRow(sender, args);
        });
        _contact = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.ContactTapped, SelectPointerRow);
    }
    public event EventHandler<DrawingSelectionRequestedEventArgs>? SelectionRequested;
    private bool RequestRow(DrawingTreeRow row, ModifierKeys modifiers, DrawingSelectionAction action)
    {
        if (_treeContext is not { } context || !context.IsCurrent(row)) return false;
        var request = new DrawingSelectionRequestedEventArgs(action, modifiers, row.Item, row.Index);
        SelectionRequested?.Invoke(this, request);
        if (request.Cancel || request.Handled || !context.IsCurrent(row) || !IsInputEnabled) return false;
        if (request.Action == DrawingSelectionAction.SelectAll)
        {
            if ((SelectionMode & SelectionMode.Multiple) == 0) return false;
            var indices = context.Rows.Where(context.IsEnabled).Select(r => r.Index).ToArray();
            return context.SetVisibleSelection(indices, indices.Length > 0 ? indices[0] : -1);
        }
        if (request.Action == DrawingSelectionAction.MoveCurrent) return true;
        return context.Select(row, request.Action is DrawingSelectionAction.Extend or DrawingSelectionAction.AppendRange,
            request.Action is DrawingSelectionAction.Toggle or DrawingSelectionAction.AppendRange);
    }
    private void SelectPointerRow(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (args.Handled || !IsInputEnabled || _treeContext is not { IsActive: true } context ||
            args.Pointer.Device == PointerDeviceType.Mouse && args.Pointer.Button != MouseButton.Left) return;
        for (var element = args.OriginalSource; element is not null && !ReferenceEquals(element, this); element = element.VisualParent)
        {
            if (element is IDrawingTreeRowElement { Row: { } row } && context.IsCurrent(row))
            {
                if (RequestRow(row, args.Pointer.Modifiers, DrawingSelectionRequestedEventArgs.FromModifiers(args.Pointer.Modifiers)))
                { Focus(); args.Handled = true; }
                return;
            }
            if (element.Focusable || element is IDrawingPointerInputOwner) return;
        }
    }

    public bool GetIsExpanded(object item) => item is DrawingTreeViewItem node ? node.IsExpanded : _expanded.TryGetValue(item, out var state) && state.Value;
    public void SetIsExpanded(object item, bool expanded)
    {
        if (item is null) throw new ArgumentNullException(nameof(item));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingTreeView));
        using var update = BeginSceneUpdate();
        if (item is DrawingTreeViewItem node) node.IsExpanded = expanded;
        else { _expanded.GetValue(item, static _ => new ExpandedState()).Value = expanded; RefreshItems(); }
        if (expanded && !IsDisposed) ItemExpanded?.Invoke(this, new DrawingTreeExpansionEventArgs(item));
        if (expanded && LoadChildrenAsync is not null && HasUnloadedChildren?.Invoke(item) == true) _ = ExpandAsync(item);
        else if (!expanded) CancelLoad(item);
    }
    public void RefreshItems()
    {
        if (IsDisposed) return;
        if (_rebuilding) { _pending = true; return; }
        _semanticItemsVersion++; _semanticRows = null;
        using var update = BeginSceneUpdate();
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Tree.Refresh", nameof(DrawingTreeView));
        var previousSelectionCount = _selectedRows.Count; var previousPrimary = SelectedItem;
        _rebuilding = true;
        try
        {
            var passes = 0;
            do
            {
                _pending = false;
                PruneLoads();
                var rows = new List<Row>(); var collections = new HashSet<INotifyCollectionChanged>(); var nodes = new HashSet<DrawingTreeViewItem>();
                var models = new HashSet<INotifyPropertyChanged>();
                var active = new HashSet<object>(ReferenceComparer.Instance);
                Build(ItemsSource ?? Items, null, 0, rows, collections, nodes, models, active);
                foreach (var subscription in _collectionSubscriptions.Values) subscription.Dispose(); _collectionSubscriptions.Clear();
                foreach (var subscription in _nodeSubscriptions.Values) subscription.Dispose(); _nodeSubscriptions.Clear();
                foreach (var subscription in _modelSubscriptions.Values) subscription.Dispose(); _modelSubscriptions.Clear();
                _collections.Clear(); _nodes.Clear();
                foreach (var collection in collections) { _collections.Add(collection); _collectionSubscriptions[collection] = new DrawingWeakCollectionSubscription<DrawingTreeView>(collection, this, static (owner, sender, args) => owner.SourceChanged(sender, args)); }
                foreach (var node in nodes) { _nodes.Add(node); _nodeSubscriptions[node] = new DrawingWeakPropertySubscription<DrawingTreeView>(node, this, static (owner, sender, args, _) => owner.NodeChanged(sender, args)); }
                _models.Clear(); foreach (var model in models) { _models.Add(model); _modelSubscriptions[model] = new DrawingWeakPropertySubscription<DrawingTreeView>(model, this, static (owner, sender, args, _) => owner.ModelChanged(sender, args)); }
                _rows = rows;
                if (_keyboardRow is { } cursor) _keyboardRow = rows.FirstOrDefault(candidate => SamePath(candidate, cursor));
                for (var index = 0; index < rows.Count; index++) rows[index].Index = index;
                foreach (var siblings in rows.GroupBy(row => row.Parent)) {
                    var count = siblings.Count(); var position = 0;
                    foreach (var row in siblings) { row.PositionInSet = ++position; row.SetSize = count; }
                }
                PruneSelection();
                UpdateSelectionPath();
                var restoreFocus = _presentationPart is not null && DrawingFocus.IsFocusWithin(_presentationPart);
                _synchronizing = true;
                try
                {
                    _presenter?.Synchronize();
                    if (SelectedItem is not null && !IsItemSelected(SelectedItem)) PublishSelection(_selectedRows.LastOrDefault()?.Item);
                    NormalizeTreeSelection(); ApplyListSelection();
                }
                finally { _synchronizing = false; }
                if (restoreFocus) _presentationPart?.Focus();
                _treeContext?.Notify();
                if (++passes >= 16 && _pending) throw new InvalidOperationException("Tree updates did not settle.");
            } while (_pending);
        }
        finally { _rebuilding = false; }
        InvalidateMeasure();
        if (ReferenceEquals(previousPrimary, SelectedItem) && previousSelectionCount != _selectedRows.Count) SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
    private void Build(IEnumerable source, Row? parent, int depth, List<Row> rows,
        HashSet<INotifyCollectionChanged> collections, HashSet<DrawingTreeViewItem> nodes, HashSet<INotifyPropertyChanged> models, HashSet<object> active, bool includeCollapsed = false)
    {
        if (depth > 256) throw new InvalidOperationException("Tree hierarchy exceeds 256 levels or contains a cycle.");
        if (source is INotifyCollectionChanged observed && !ReferenceEquals(observed, Items)) collections.Add(observed);
        var sourceIndex = 0;
        foreach (var item in source)
        {
            var currentSourceIndex = sourceIndex++;
            if (rows.Count >= 100000) throw new InvalidOperationException("Expanded tree exceeds the 100000-row safety limit.");
            if (item is DrawingTreeViewItem { IsDisposed: true }) continue;
            if (item is not null && !active.Add(item)) throw new InvalidOperationException("Tree hierarchy contains a cycle.");
            var node = item as DrawingTreeViewItem;
            if (node is not null) nodes.Add(node);
            else if (item is INotifyPropertyChanged model) models.Add(model);
            var children = ChildrenOf(item);
            if (children is INotifyCollectionChanged childObserved) collections.Add(childObserved);
            var hasChildren = HasAny(children) || HasChildrenSelector?.Invoke(item) == true || item is not null && HasUnloadedChildren?.Invoke(item) == true && !HasLoadedChildren(item);
            var row = new Row(item, parent, depth, hasChildren) { SourceIndex = currentSourceIndex }; rows.Add(row);
            if (hasChildren && children is not null && item is not null && (includeCollapsed || GetIsExpanded(item))) Build(children, row, depth + 1, rows, collections, nodes, models, active, includeCollapsed);
            if (item is not null) active.Remove(item);
        }
    }
    private static bool HasAny(IEnumerable? source)
    {
        if (source is null) return false;
        if (source is ICollection collection) return collection.Count > 0;
        var iterator = source.GetEnumerator();
        try { return iterator.MoveNext(); } finally { (iterator as IDisposable)?.Dispose(); }
    }
    private void SourceChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshItems();
    // Expansion/loaded children, presenter and selection stay synchronous. Only
    // scene invalidation/input synchronization waits for this UI operation to settle.
    private IDisposable? BeginSceneUpdate()
        => DrawingUpdates.Begin(this);
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Header bindings update independently; a label edit must not recreate every realized row.
        if (ItemEnabledSelector is not null || ItemTemplate is not DrawingTreeDataTemplate { ChildrenPropertyNames: { } names } ||
            string.IsNullOrEmpty(e.PropertyName) || names.Contains(e.PropertyName)) RefreshItems();
    }
    private void NodeChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName is nameof(DrawingTreeViewItem.IsExpanded) or nameof(DrawingTreeViewItem.Header) or nameof(DrawingTreeViewItem.HeaderTemplate) or nameof(DrawingTreeViewItem.IsEnabled)) RefreshItems(); }
    private void UpdateSelectionPath()
    {
        if (SelectedItem is null) _selectedPath = null;
        else
        {
            var row = _rows.FirstOrDefault(candidate => ReferenceEquals(candidate.Item, SelectedItem)) ??
                _selectedRows.FirstOrDefault(candidate => ReferenceEquals(candidate.Item, SelectedItem));
            if (row is not null) _selectedPath = row;
            else if (!ReferenceEquals(_selectedPath?.Item, SelectedItem)) _selectedPath = null;
        }
        foreach (var subscription in _pathSubscriptions.Values) subscription.Dispose(); _pathSubscriptions.Clear();
        _pathCollections.Clear();
        // Observe every selected path, including collapsed non-primary descendants.
        foreach (var selected in _selectedRows.Cast<Row?>().Append(_selectedPath))
            for (var row = selected; row is not null; row = row.Parent)
                if (SourceOf(row) is INotifyCollectionChanged collection && !ReferenceEquals(collection, Items) && _pathCollections.Add(collection))
                    _pathSubscriptions[collection] = new DrawingWeakCollectionSubscription<DrawingTreeView>(collection, this, static (owner, sender, args) => owner.SelectedPathChanged(sender, args));
    }
    private void SelectedPathChanged(object? sender, NotifyCollectionChangedEventArgs e)
    { if (sender is INotifyCollectionChanged collection && _pathCollections.Contains(collection) && !_collections.Contains(collection)) RefreshItems(); }
    private IEnumerable? ChildrenOf(object? item) => LoadedChildren(item) ?? (ChildrenSelector is { } selector ? selector(item) : item is DrawingTreeViewItem node
        ? node.Items : (ItemTemplate as IDrawingTreeDataTemplate)?.GetChildren(item));
    private IEnumerable? SourceOf(Row row) => row.Parent is null ? ItemsSource ?? Items : ChildrenOf(row.Parent.Item);
    private bool SelectionPathExists()
    {
        for (var row = _selectedPath; row is not null; row = row.Parent)
        {
            var source = SourceOf(row);
            var found = false;
            if (source is not null) foreach (var item in source)
                if (ReferenceEquals(item, row.Item)) { found = true; break; }
            if (!found) return false;
        }
        return true;
    }
    private void SynchronizeSelection()
    {
        PublishNodeSelection();
        if (_synchronizing || _presenter is null) return;
        _synchronizing = true;
        try { ApplyListSelection(); _treeContext?.Notify(); }
        finally { _synchronizing = false; }
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        var part = e.NameScope.Find("PART_ItemsPresenter");
        var presenter = part as IDrawingTreeViewPresenter;
        if (presenter is null && part is DrawingListBox legacy)
        {
            presenter = new DrawingLegacyTreePresenter(legacy);
            OwnTemplateElement(presenter);
        }
        if (presenter is null || part is null) return;
        var context = new TreePresentationContext(this);
        _presenter = presenter; _presentationPart = part; _treeContext = context;
        var attachment = DrawingPresenterAttachment.Attach(this, part, () =>
        {
            if (ReferenceEquals(_treeContext, context))
            { _presenter = null; _presentationPart = null; _treeContext = null; _treePresentation = null; }
            context.Dispose();
        }, () => presenter.Attach(context));
        if (context.IsActive) { _treePresentation = attachment; RefreshItems(); }
        else attachment.Dispose();
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        var session = _treePresentation; _treePresentation = null;
        var cleanup = new DrawingNotificationBatch(); cleanup.Dispose(session); cleanup.Run(() => base.OnTemplateRemoving(e)); cleanup.ThrowIfAny();
    }
    protected override Size MeasureOverride(Size constraint)
        => base.MeasureOverride(new Size(constraint.Width, Height > 0 ? Math.Min(Height, constraint.Height) : constraint.Height));
    internal bool FocusSelectedOrFirstEnabledItem(bool preferViewport = false)
    {
        if (!Focus() || _treeContext is not { IsActive: true } context) return false;
        var index = _rows.FindIndex(row => ReferenceEquals(row.Item, SelectedItem) && IsSemanticRowEnabled(row));
        if (preferViewport && _presentationPart is DrawingListBox
            { Scroll: DrawingScrollViewer { Items: { IsHorizontal: false } items, VerticalOffset: > 0 } scroll })
        {
            var first = items.RealizationStart;
            var end = Math.Min(_rows.Count, first + items.ItemContainers.Count);
            bool FullyVisible(int candidate)
            {
                if (candidate < first || candidate >= end) return false;
                var bounds = items.GetItemBounds(candidate);
                return bounds.Top >= scroll.VerticalOffset && bounds.Bottom <= scroll.VerticalOffset + scroll.ViewportHeight;
            }
            if (!FullyVisible(index))
                for (var candidate = first; candidate < end; candidate++)
                    if (FullyVisible(candidate) && IsSemanticRowEnabled(_rows[candidate]))
                    { index = candidate; break; }
        }
        if (index < 0) index = _rows.FindIndex(IsSemanticRowEnabled);
        if (index < 0) return true;
        var row = context.Rows[index];
        _keyboardRow = _rows[index];
        if (context.Select(row) && context.IsCurrent(row)) _presenter?.ScrollIntoView(index);
        return true;
    }
    /// <summary>Handles keys owned by this tree after composition and nested input checks.</summary>
    protected virtual void OnNavigationKeyDown(KeyEventArgs key)
    {
        if ((key.Modifiers & ModifierKeys.Alt) != 0) return;
        if (_treeContext is { IsActive: true } context && _rows.Count > 0)
        {
            var command = key.Modifiers.HasPrimary();
            var shift = (key.Modifiers & ModifierKeys.Shift) != 0;
            var current = _keyboardRow is { } cursor ? _rows.IndexOf(cursor) : _rows.FindIndex(candidate => ReferenceEquals(candidate.Item, SelectedItem));
            var page = Math.Max(1, (int)((_presenter?.ItemsViewport?.LayoutRect.Height ?? LayoutRect.Height) / ItemExtent));
            var index = SelectionKeyBindings.ActionKey(key) switch
            {
                Key.Down => current < 0 ? 0 : Math.Min(_rows.Count - 1, current + 1),
                Key.Up => current < 0 ? _rows.Count - 1 : Math.Max(0, current - 1),
                Key.Home => 0, Key.End => _rows.Count - 1,
                Key.PageDown => current < 0 ? 0 : Math.Min(_rows.Count - 1, current + page),
                Key.PageUp => current < 0 ? 0 : Math.Max(0, current - page),
                Key.Space => current < 0 ? 0 : current,
                _ => -1
            };
            if (SelectionKeyBindings.ActionKey(key) == Key.A && (SelectionMode & SelectionMode.Multiple) != 0)
            {
                RequestRow(context.Rows[Math.Max(0, current)], key.Modifiers, DrawingSelectionAction.SelectAll); key.Handled = true; return;
            }
            if (index >= 0)
            {
                var direction = SelectionKeyBindings.ActionKey(key) is Key.Up or Key.End or Key.PageUp ? -1 : 1;
                while (index >= 0 && index < _rows.Count && !context.IsEnabled(context.Rows[index])) index += direction;
                if (index < 0 || index >= _rows.Count) return;
                var occurrence = context.Rows[index];
                var action = command && !shift && SelectionKeyBindings.ActionKey(key) != Key.Space || SelectionKeyBindings.ActionKey(key) == Key.Space && key.IsRepeat
                    ? DrawingSelectionAction.MoveCurrent : DrawingSelectionRequestedEventArgs.FromModifiers(key.Modifiers);
                if (RequestRow(occurrence, key.Modifiers, action) && context.IsCurrent(occurrence))
                {
                    _keyboardRow = _rows[index];
                    _presenter?.ScrollIntoView(index);
                }
                InvalidateVisual();
                key.Handled = true; return;
            }
        }
        if (SelectionKeyBindings.ActionKey(key) is not (Key.Left or Key.Right or Key.Return) ||
            (_keyboardRow ?? _rows.FirstOrDefault(candidate => ReferenceEquals(candidate.Item, SelectedItem))) is not Row row || row.Item is null) return;
        if (!IsSemanticRowEnabled(row)) return;
        var logicalKey = DrawingFlowLayout.LogicalKey(this, SelectionKeyBindings.ActionKey(key));
        if (logicalKey == Key.Right && row.HasChildren)
        {
            if (!GetIsExpanded(row.Item)) SetIsExpanded(row.Item, true);
            else
            {
                var child = _rows.Skip(_rows.IndexOf(row) + 1).TakeWhile(candidate => candidate.Depth > row.Depth).FirstOrDefault(IsSemanticRowEnabled);
                if (child is not null) RequestRelative(child, key.Modifiers);
            }
        }
        else if (logicalKey == Key.Left)
        {
            if (GetIsExpanded(row.Item)) SetIsExpanded(row.Item, false);
            else if (row.Parent is { } parent) RequestRelative(parent, key.Modifiers);
        }
        else if (SelectionKeyBindings.ActionKey(key) == Key.Return && row.HasChildren) SetIsExpanded(row.Item, !GetIsExpanded(row.Item));
        else return;
        var selected = _rows.FindIndex(r => ReferenceEquals(r.Item, SelectedItem));
        if (selected >= 0) _presenter?.ScrollIntoView(selected);
        key.Handled = true;
    }
    private void RequestRelative(Row row, ModifierKeys modifiers)
    {
        var index = _rows.IndexOf(row);
        if (index < 0) return;
        if (_treeContext is { IsActive: true } context)
            RequestRow(context.Rows[index], modifiers, DrawingSelectionAction.Replace);
        else
        {
            var request = new DrawingSelectionRequestedEventArgs(DrawingSelectionAction.Replace, modifiers, row.Item, index);
            SelectionRequested?.Invoke(this, request);
            if (!request.Cancel && !request.Handled && !IsDisposed && request.Action == DrawingSelectionAction.Replace &&
                index < _rows.Count && ReferenceEquals(_rows[index], row)) SelectedItem = row.Item;
        }
    }
    private bool BelongsToTreeRow(IDrawingElement? source)
    {
        for (var current = source; current is not null && !ReferenceEquals(current, this); current = current.VisualParent)
        {
            if (current is IDrawingTreeRowElement { Row: { } row } && _treeContext?.IsCurrent(row) == true) return true;
            if (current.Focusable || current is IDrawingPointerInputOwner) return false;
        }
        return false;
    }
    protected override void OnDispose()
    {
        var cleanup = new DrawingNotificationBatch(); cleanup.Run(ResetLoads); _selectedRows.Clear(); ItemMoving = ItemMoved = null; LoadCompleted = null;
        _press.Dispose(); _contact.Dispose(); Items.CollectionChanged -= SourceChanged;
        foreach (var subscription in _collectionSubscriptions.Values) subscription.Dispose(); _collectionSubscriptions.Clear();
        foreach (var subscription in _nodeSubscriptions.Values) subscription.Dispose(); _nodeSubscriptions.Clear();
        foreach (var subscription in _modelSubscriptions.Values) subscription.Dispose(); _modelSubscriptions.Clear();
        foreach (var subscription in _pathSubscriptions.Values) subscription.Dispose(); _pathSubscriptions.Clear();
        _pathCollections.Clear();
        _collections.Clear(); _nodes.Clear(); _models.Clear(); _expanded = new(); _rows.Clear(); _selectedPath = _keyboardRow = null; cleanup.Run(() => Items.Clear());
        cleanup.Dispose(_treePresentation); _treePresentation = null;
        cleanup.Run(base.OnDispose); cleanup.ThrowIfAny();
    }
    internal sealed class Row(object? item, Row? parent, int depth, bool hasChildren)
    { internal object? Item { get; } = item; internal Row? Parent { get; } = parent; internal int Depth { get; } = depth; internal bool HasChildren { get; } = hasChildren; internal int Index = -1, PositionInSet, SetSize, SourceIndex; internal DrawingTreeRow? Presentation; }
    private sealed class ExpandedState { internal bool Value; }
    private sealed class ReferenceComparer : IEqualityComparer<object>
    {
        internal static readonly ReferenceComparer Instance = new();
        public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);
        public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
    }
}
