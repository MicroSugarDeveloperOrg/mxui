using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTreeView : IDrawingSemanticVirtualSelection, IDrawingSemanticTemplateItemsOwner
{
    public bool HidesTemplateItemSemantics => true;
    private long _semanticItemsVersion;
    private List<Row>? _semanticRows;
    public long SemanticItemsVersion => _semanticItemsVersion;
    public Func<object?, string?>? SemanticItemNameSelector { get; set; }
    private List<Row> SemanticRows
    {
        get
        {
            if (_semanticRows is { } cached) return cached;
            var rows = new List<Row>(); var collections = new HashSet<System.Collections.Specialized.INotifyCollectionChanged>();
            var nodes = new HashSet<DrawingTreeViewItem>(); var models = new HashSet<System.ComponentModel.INotifyPropertyChanged>();
            Build(ItemsSource ?? Items, null, 0, rows, collections, nodes, models, new HashSet<object>(ReferenceComparer.Instance), true);
            for (var i = 0; i < rows.Count; i++) rows[i].Index = i;
            foreach (var siblings in rows.GroupBy(row => row.Parent)) {
                var position = 0; var count = siblings.Count();
                foreach (var row in siblings) { row.PositionInSet = ++position; row.SetSize = count; }
            }
            // Observe loaded logical branches discovered by a query, including collapsed ones.
            foreach (var collection in collections) if (_collections.Add(collection)) _collectionSubscriptions[collection] = new DrawingWeakCollectionSubscription<DrawingTreeView>(collection, this, static (owner, sender, args) => owner.SourceChanged(sender, args));
            foreach (var node in nodes) if (_nodes.Add(node)) _nodeSubscriptions[node] = new DrawingWeakPropertySubscription<DrawingTreeView>(node, this, static (owner, sender, args, _) => owner.NodeChanged(sender, args));
            foreach (var model in models) if (_models.Add(model)) _modelSubscriptions[model] = new DrawingWeakPropertySubscription<DrawingTreeView>(model, this, static (owner, sender, args, _) => owner.ModelChanged(sender, args));
            return _semanticRows = rows;
        }
    }
    public bool TryGetSemanticVirtualItem(int index, out DrawingSemanticVirtualItem item)
    {
        item = default;
        if (IsDisposed || index < 0 || index >= SemanticRows.Count) return false;
        var row = SemanticRows[index];
        item = new(SemanticItemNameSelector?.Invoke(row.Item) ?? (row.Item as DrawingTreeViewItem)?.Header as string ?? row.Item as string ?? string.Empty,
            IsInputEnabled && IsSemanticRowEnabled(row), IsItemSelected(row.Item), DrawingSemanticRole.TreeItem,
            new(row.Depth + 1, row.PositionInSet, row.SetSize, row.Parent?.Index ?? -1),
            !row.HasChildren ? DrawingSemanticExpansionState.Leaf : row.Item is { } value && GetIsExpanded(value) ? DrawingSemanticExpansionState.Expanded : DrawingSemanticExpansionState.Collapsed);
        return true;
    }
    public virtual bool SelectSemanticVirtualItem(int index, bool selected, bool addToSelection)
    {
        if (!TryGetSemanticVirtualItem(index, out var state) || !state.IsEnabled || !IsVisible ||
            addToSelection && !SemanticCanSelectMultiple && !state.IsSelected && _selectedRows.Count > 0 ||
            !selected && SemanticIsSelectionRequired && state.IsSelected && _selectedRows.Count == 1) return false;
        var row = SemanticRows[index];
        if (selected) _keyboardRow = _rows.FirstOrDefault(candidate => SamePath(candidate, row));
        if (selected) { if (!addToSelection) _selectedRows.Clear(); if (!IsItemSelected(row.Item)) _selectedRows.Add(row); }
        else _selectedRows.RemoveAll(candidate => ReferenceEquals(candidate.Item, row.Item));
        PublishSelection(selected ? row.Item : _selectedRows.LastOrDefault()?.Item);
        InvalidateVisual();
        return !IsDisposed && IsItemSelected(row.Item) == selected;
    }
    public bool RealizeSemanticVirtualItem(int index)
    {
        if (!TryGetSemanticVirtualItem(index, out _)) return false;
        var row = SemanticRows[index]; var ancestors = new Stack<object>();
        for (var parent = row.Parent; parent is not null; parent = parent.Parent) if (parent.Item is { } value) ancestors.Push(value);
        using var update = DrawingUpdates.Begin(this);
        foreach (var ancestor in ancestors) if (!GetIsExpanded(ancestor)) SetIsExpanded(ancestor, true);
        var visibleIndex = _rows.FindIndex(candidate => SamePath(candidate, row));
        if (visibleIndex < 0 || _presenter is null) return false;
        _presenter.ScrollIntoView(visibleIndex); _presentationPart?.UpdateLayout(); return true;
    }
    public bool ExpandSemanticVirtualItem(int index, bool expanded)
    {
        if (!TryGetSemanticVirtualItem(index, out var state) || !state.IsEnabled || !IsVisible || state.Expansion == DrawingSemanticExpansionState.Leaf || SemanticRows[index].Item is not { } item) return false;
        SetIsExpanded(item, expanded); return !IsDisposed && GetIsExpanded(item) == expanded;
    }
    public bool SetSemanticSelectionAll(bool selected)
    {
        if (IsDisposed || !IsVisible || !IsInputEnabled || selected && !SemanticCanSelectMultiple || !selected && SemanticIsSelectionRequired) return false;
        using var update = DrawingUpdates.Begin(this); _selectedRows.Clear();
        if (selected) foreach (var row in SemanticRows) if (IsSemanticRowEnabled(row)) _selectedRows.Add(row);
        PublishSelection(_selectedRows.FirstOrDefault()?.Item); InvalidateVisual(); return !IsDisposed;
    }
    public static readonly BindableProperty<DrawingTreeView, string?> AutomationNameProperty =
        BindableProperty<DrawingTreeView, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Tree;
    public string? SemanticName => AutomationName;
    public bool IsSemanticEnabled => IsInputEnabled;
    public bool InvokeSemantic() => !IsDisposed && IsVisible && IsInputEnabled && Focus();
    public int SemanticItemCount => IsDisposed ? 0 : SemanticRows.Count;
    public bool SemanticCanSelectMultiple => (SelectionMode & SelectionMode.Multiple) != 0;
    public bool SemanticIsSelectionRequired => (SelectionMode & SelectionMode.AlwaysSelected) != 0;
    public int SemanticFocusedIndex => _keyboardRow is { } cursor
        ? SemanticRows.FindIndex(row => SamePath(row, cursor)) : SelectedItem is null ? -1 : SemanticRowIndex(SelectedItem);
    public IReadOnlyList<int> SemanticSelectedIndexes => SemanticRows.Where(row => IsItemSelected(row.Item)).Select(row => row.Index).ToArray();
    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index)
    {
        if (IsDisposed || index < 0 || index >= SemanticRows.Count || _presenter is null) return null;
        var logical = SemanticRows[index];
        if (!RealizeSemanticVirtualItem(index)) return null;
        var visibleIndex = _rows.FindIndex(candidate => SamePath(candidate, logical));
        if (visibleIndex < 0) return null;
        var item = _presenter?.GetSemanticItem(visibleIndex);
        var logicalIndex = SemanticRows.FindIndex(candidate => SamePath(candidate, logical));
        return item is not null && !item.IsDisposed && DrawingSemanticTree.Contains(this, item) &&
            ReferenceEquals(item.SemanticSelectionOwner, this) && item.SemanticItemIndex == logicalIndex ? item : null;
    }
    internal int SemanticRowIndex(object? item) => SemanticRows.FindIndex(row => ReferenceEquals(row.Item, item));
    private bool IsSemanticRowEnabled(Row row)
    {
        for (Row? current=row; current is not null; current=current.Parent)
            if (current.Item is IDrawingElement { IsInputEnabled:false } || ItemEnabledSelector?.Invoke(current.Item) == false) return false;
        return true;
    }
}
public partial class DrawingTreeViewRow : IDrawingSemanticHierarchyElement, IDrawingSemanticExpandCollapseElement
{
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.TreeItem;
    public static readonly BindableProperty<DrawingTreeViewRow, string?> AutomationNameProperty =
        BindableProperty<DrawingTreeViewRow, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public string? SemanticName
    {
        get
        {
            if (AutomationName is { } name) return name;
            if (_row is { } row && _context is { IsActive: true } context &&
                context.SelectionOwner is IDrawingSemanticVirtualSelection source &&
                source.TryGetSemanticVirtualItem(context.GetSemanticIndex(row), out var item)) return item.Name;
            return PresentationContent as string;
        }
    }
    public bool IsSemanticEnabled => IsInputEnabled && _row is { } row && _context?.IsEnabled(row) == true;
    public IDrawingSemanticSelectionElement? SemanticSelectionOwner => _context?.SelectionOwner;
    public int SemanticItemIndex => _row is { } row ? _context?.GetSemanticIndex(row) ?? -1 : -1;
    public DrawingSemanticHierarchyState SemanticHierarchyState => _row is { } row ? _context?.GetHierarchy(row) ?? default : default;
    public bool SemanticIsSelected => _row is { } row && _context?.IsSelected(row) == true;
    public bool SelectSemantic(bool selected, bool addToSelection = false) => !IsDisposed && IsVisible && IsInputEnabled &&
        _row is { } row && _context?.SelectSemantic(row, selected, addToSelection) == true;
    public bool InvokeSemantic() => SelectSemantic(true);
    public DrawingSemanticExpansionState SemanticExpansionState => !HasChildren ? DrawingSemanticExpansionState.Leaf :
        _row is { } row && _context?.IsExpanded(row) == true ? DrawingSemanticExpansionState.Expanded : DrawingSemanticExpansionState.Collapsed;
    public bool SetSemanticExpanded(bool expanded) => !IsDisposed && IsVisible && IsInputEnabled && _row is { } row &&
        _context?.SetExpanded(row, expanded) == true;
}
