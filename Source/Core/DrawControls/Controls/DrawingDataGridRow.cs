using MicroSugar.Mxui.Data;
using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>One realized row, with one model subscription and only viewport-column cells.</summary>
[DrawingPseudoClasses("editing", "invalid", "odd", "even")]
public class DrawingDataGridRow : DrawingListBoxItem, IDrawingSemanticTablePartElement
{
    public override Type? ChildClipStateOwner => typeof(DrawingDataGridRow);
    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.Row;
    public override string? SemanticName => DrawingControlText.Get(this,"Grid.Row",new Dictionary<string,object?>{{"row",ItemIndex+1}});
    public override bool IsSemanticEnabled => IsInputEnabled;
    public IDrawingSemanticTableElement? SemanticTable => Owner;
    public int SemanticRowIndex => ItemIndex;
    public int SemanticColumnIndex => -1;
    public override bool SemanticIsSelected => IsSelected;
    public override bool SelectSemantic(bool selected, bool addToSelection = false) => Owner?.SelectSemanticCell(ItemIndex, -1, selected, addToSelection) == true;
    public override bool InvokeSemantic() => SelectSemantic(true);
    private readonly DrawingPanel _cells = new();
    private readonly DrawingPanel _frozenCells = new(), _scrollingCells = new();
    private readonly Dictionary<int, DrawingDataGridCell> _realized = new();
    private readonly Stack<DrawingDataGridCell> _spare = new();
    private readonly List<int> _retiredColumnIndexes = new();
    private DrawingDataGridCell[]? _cellSnapshot;
    internal DrawingDataGridCell[] CellSnapshot => _cellSnapshot ??= _realized.Values.ToArray();
    private INotifyPropertyChanged? _observed;
    private IDisposable? _itemSubscription;
    private DrawingContentPresenter? _details;
    private IDrawingElement? _detailsVisual;
    private IDrawingDataTemplate? _detailsTemplate;
    private object? _inputItem;
    private long _inputRevision = -1;
    internal DrawingDataGrid? Owner { get; private set; }
    public IReadOnlyCollection<DrawingDataGridCell> RealizedCells => _realized.Values;
    public DrawingDataGridRow() { _cells.Children.Add(_frozenCells); _cells.Children.Add(_scrollingCells); Content = _cells; }
    /// <summary>Standard XAML DataGridRow :editing / :invalid, from the realized cells of this row.</summary>
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        bool editing = false, invalid = false;
        foreach (var cell in CellSnapshot) { editing |= cell.IsEditing; invalid |= cell.HasError; }
        if (editing) yield return "editing";
        if (invalid) yield return "invalid";
        // 1-based like :nth-child(odd): the first data row is odd. Group header rows are not counted.
        if (ItemIndex >= 0) yield return (ItemIndex & 1) == 0 ? "odd" : "even";
    }
    private DrawingDataGridPartAppearance _appearance;
    internal void ApplyTheme(DrawingControlTheme? theme) => _appearance.ApplyTheme(this, theme);
    /// <summary>Height of the cell band (excluding row details), for presenter-drawn grid lines.</summary>
    internal double CellHeight { get; private set; }
    /// <summary>A details template for this row only; null uses the grid's RowDetailsTemplate.</summary>
    public static readonly BindableProperty<DrawingDataGridRow, IDrawingDataTemplate?> DetailsTemplateProperty =
        BindableProperty<DrawingDataGridRow, IDrawingDataTemplate?>.Create(nameof(DetailsTemplate), null, propertyChanged: static (row, _, _) => row.Owner?.InvalidateMeasure());
    private static readonly BindablePropertyKey<DrawingDataGridRow, int> IndexKey = BindableProperty<DrawingDataGridRow, int>.CreateReadOnly(nameof(Index), -1);
    /// <summary>The source row index this container shows (-1 when unbound).</summary>
    public static readonly BindableProperty<DrawingDataGridRow, int> IndexProperty = IndexKey.BindableProperty;
    public IDrawingDataTemplate? DetailsTemplate { get => GetValue(DetailsTemplateProperty); set => SetValue(DetailsTemplateProperty, value); }
    public int Index => GetValue(IndexProperty);
    /// <summary>Content of this row's row header (standard DataGridRow.Header), shown when the grid shows row headers.</summary>
    public static readonly BindableProperty<DrawingDataGridRow, object?> HeaderProperty = BindableProperty<DrawingDataGridRow, object?>.Create(nameof(Header), null);
    public object? Header { get => GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }
    private static readonly BindablePropertyKey<DrawingDataGridRow, bool> IsValidKey = BindableProperty<DrawingDataGridRow, bool>.CreateReadOnly(nameof(IsValid), true);
    /// <summary>False while one of the row's cells is invalid (standard IsValid).</summary>
    public static readonly BindableProperty<DrawingDataGridRow, bool> IsValidProperty = IsValidKey.BindableProperty;
    public bool IsValid => GetValue(IsValidProperty);
    /// <summary>The realized row header beside this row, if row headers are shown.</summary>
    internal DrawingDataGridRowHeader? RowHeader { get; set; }
    internal void RefreshValidity()
    {
        var valid = true; foreach (var cell in _realized.Values) if (cell.HasError) { valid = false; break; }
        SetValue(IsValidKey, valid);
    }
    /// <summary>Whether this row's details are expanded in the grid.</summary>
    public bool AreDetailsVisible
    {
        get => Owner is { } owner && ItemIndex >= 0 && owner.IsRowDetailsExpanded(ItemIndex);
        set { if (Owner is { IsDisposed: false } owner && ItemIndex >= 0 && ItemIndex < owner.Rows.Count) owner.SetRowDetailsExpanded(ItemIndex, value); }
    }
    private DrawingDataGrid? _detailsOwner;
    internal void Bind(DrawingDataGrid owner, int index, object? item)
    {
        var parityChanged = ItemIndex < 0 || ((ItemIndex ^ index) & 1) != 0;
        Owner = owner; SetOwner(owner); ItemIndex = index; SetValue(IndexKey, index);
        if (parityChanged) InvalidateVisual();
        _inputItem = item; _inputRevision = owner.DataRevision;
        if (ReferenceEquals(Item, item)) return;
        ReleaseDetails();
        foreach (var cell in _realized.Values) owner.CancelEditForRecycle(cell);
        _itemSubscription?.Dispose(); _itemSubscription = null;
        _observed = null;
        Item = item; DataContext = item;
        if (IsDisposed || owner.IsDisposed) return;
        _observed = item as INotifyPropertyChanged;
        if (_observed is not null) _itemSubscription = new DrawingWeakPropertySubscription<DrawingDataGridRow>(
            _observed, this, static (row, sender, args, _) => row.ItemChanged(sender, args));
    }
    internal bool TryGetInputItem(DrawingDataGrid owner, int index, out object? item)
    {
        item = _inputItem;
        return !IsDisposed && ReferenceEquals(Owner, owner) && ItemIndex == index && _inputRevision == owner.DataRevision;
    }
    internal void ArrangeCells(IReadOnlyList<DrawingDataGridPresenter.ColumnSlot> slots, ISet<int> wanted, double offset, double width, double height, double frozenExtent, bool refreshValues, bool membershipChanged)
    {
        using (DrawingStyles.BeginUpdate()) PrepareCells(slots, wanted, refreshValues, membershipChanged);
        ArrangePreparedCells(slots, offset, width, height, frozenExtent);
    }
    // Membership/data/state can be prepared for the entire viewport under one
    // style transaction. Geometry is deliberately applied only after it flushes.
    internal void PrepareCells(IReadOnlyList<DrawingDataGridPresenter.ColumnSlot> slots, ISet<int> wanted, bool refreshValues, bool membershipChanged)
    {
        if (Owner is not { } owner || IsDisposed) return;
        if (!membershipChanged && !refreshValues) return;
        var free = new Queue<DrawingDataGridCell>(); _retiredColumnIndexes.Clear();
        var frozenEdge = -1;
        foreach (var slot in slots) if (slot.Frozen) frozenEdge = slot.Index;
        foreach (var pair in _realized) if (!wanted.Contains(pair.Key) || owner.GetMerge(ItemIndex, pair.Key) is not null) _retiredColumnIndexes.Add(pair.Key);
        foreach (var index in _retiredColumnIndexes) { free.Enqueue(_realized[index]); _realized.Remove(index); _cellSnapshot = null; }
        try
        {
            foreach (var slot in slots)
            {
                if (IsDisposed || owner.IsDisposed) break;
                if (owner.GetMerge(ItemIndex, slot.Index) is not null) continue;
                var entering = !_realized.TryGetValue(slot.Index, out var cell);
                if (entering)
                {
                    cell = free.Count > 0 ? free.Dequeue() : _spare.Count > 0 ? _spare.Pop() : new DrawingDataGridCell();
                    cell.IsVisible = true;
                    _realized.Add(slot.Index, cell);
                    _cellSnapshot = null;
                }
                if (cell!.IsDisposed) continue;
                var parent = slot.Frozen ? _frozenCells : _scrollingCells;
                if (!ReferenceEquals(cell.VisualParent, parent))
                {
                    if (cell.VisualParent is null) parent.Children.Add(cell);
                    else DrawingTree.MoveVisual(cell, parent.Children, parent.Children.Count);
                    cell.RefreshControlTheme(resourceAncestryChanged: true);
                }
                if (IsDisposed || owner.IsDisposed || cell.IsDisposed) break;
                if (entering || refreshValues || !ReferenceEquals(cell.Column, owner.Columns[slot.Index]))
                    cell.Bind(owner, Item, ItemIndex, slot.Index, owner.Columns[slot.Index]);
                if (IsDisposed || owner.IsDisposed || cell.IsDisposed) break;
                cell.SetLayoutState(slot.Frozen, slot.Frozen && slot.Index == frozenEdge, merged: false, owner.GridLinesVisibility != DrawingDataGridGridLinesVisibility.None);
                cell.IsCurrent = owner.CurrentRowIndex == ItemIndex && owner.CurrentColumnIndex == slot.Index;
                cell.IsCellSelected = owner.SelectionUnit == DrawingDataGridSelectionUnit.Cell && owner.IsCellSelected(ItemIndex, slot.Index);
            }
        }
        finally
        {
            while (free.Count > 0)
            {
                var cell = free.Dequeue(); if (cell.IsDisposed) continue; cell.ClearData();
                if (!IsDisposed && !owner.IsDisposed && slots.Count > 0 && _spare.Count < 2) { cell.IsVisible = false; _spare.Push(cell); }
                else cell.Dispose();
            }
            if (slots.Count == 0) while (_spare.Count > 0) _spare.Pop().Dispose();
        }
        if (IsDisposed || owner.IsDisposed) return;
        SynchronizeSelection(owner.SelectionUnit == DrawingDataGridSelectionUnit.Row && owner.IsIndexSelected(ItemIndex));
    }
    internal void ArrangePreparedCells(IReadOnlyList<DrawingDataGridPresenter.ColumnSlot> slots, double offset, double width, double height, double frozenExtent)
    {
        if (Owner is not { IsDisposed: false } owner || IsDisposed) return;
        CellHeight = height;
        var frozenWidth = Math.Min(width, frozenExtent);
        _frozenCells.Arrange(new Rect(0, 0, frozenWidth, height));
        _scrollingCells.Arrange(new Rect(frozenWidth, 0, Math.Max(0, width - frozenWidth), height));
        foreach (var slot in slots)
        {
            if (IsDisposed || owner.IsDisposed) return;
            if (_realized.TryGetValue(slot.Index, out var cell) && !cell.IsDisposed)
                cell.Arrange(new Rect(slot.Position(offset, frozenExtent), 0, slot.Width, height));
        }
        if (!IsDisposed && !owner.IsDisposed) _cells.Arrange(new Rect(0, 0, width, height));
    }
    internal DrawingDataGridCell? FindCell(int column) => _realized.TryGetValue(column, out var cell) ? cell : null;
    internal void ArrangeDetails(DrawingDataGrid owner, double width, double cellHeight, double detailsHeight, double detailsX = 0, double detailsWidth = double.NaN)
    {
        if (detailsHeight <= 0 || (DetailsTemplate ?? owner.RowDetailsTemplate) is null || !owner.IsRowLoaded(ItemIndex)) { if (_details is not null) { ReleaseDetails(); _details.IsVisible = false; } return; }
        else
        {
            if (_details is null) { _details = new DrawingContentPresenter(); _cells.Children.Add(_details); }
            if (!ReferenceEquals(_detailsTemplate, DetailsTemplate ?? owner.RowDetailsTemplate)) ReleaseDetails();
            if (_detailsVisual is null) { _detailsTemplate = DetailsTemplate ?? owner.RowDetailsTemplate; _detailsVisual = DrawingTree.CreateDataTemplate(_detailsTemplate!, Item, this); _details.Content = _detailsVisual; _detailsOwner = owner; if (_detailsVisual is { } loaded) owner.RaiseLoadingRowDetails(this, loaded); }
            _details.IsVisible = true; _details.Arrange(new Rect(detailsX, cellHeight, double.IsNaN(detailsWidth) ? width : detailsWidth, detailsHeight));
        }
        _cells.Arrange(new Rect(0, 0, width, cellHeight + detailsHeight));
    }
    internal double MeasureNaturalCellHeight()
    {
        double height = 0;
        foreach (var cell in _realized.Values) { cell.Measure(cell.LayoutRect.Width, double.PositiveInfinity); height = Math.Max(height, cell.DesiredSize.Height); }
        return height;
    }
    private void ReleaseDetails()
    {
        var visual = _detailsVisual; _detailsVisual = null; _detailsTemplate = null;
        if (visual is null) return;
        var detailsOwner = _detailsOwner; _detailsOwner = null;
        if (detailsOwner is { IsDisposed: false }) detailsOwner.RaiseUnloadingRowDetails(this, visual);
        try { DrawingTemplatedControl.DisposeGeneratedContent(visual); }
        finally { if (_details is not null && ReferenceEquals(_details.Content, visual)) _details.Content = null; }
    }
    internal void RefreshSelection()
    {
        if (Owner is not { } owner) return;
        SynchronizeSelection(owner.SelectionUnit == DrawingDataGridSelectionUnit.Row && owner.IsIndexSelected(ItemIndex));
        foreach (var cell in _realized.Values) { cell.IsCurrent = owner.CurrentRowIndex == ItemIndex && owner.CurrentColumnIndex == cell.ColumnIndex; cell.IsCellSelected = owner.SelectionUnit == DrawingDataGridSelectionUnit.Cell && owner.IsCellSelected(ItemIndex, cell.ColumnIndex); }
    }
    private void ItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (IsDisposed || !ReferenceEquals(sender, _observed)) return;
        using var update = DrawingUpdates.Begin(this);
        foreach (var cell in CellSnapshot)
            if (!cell.IsDisposed && (string.IsNullOrEmpty(e.PropertyName) || cell.Column?.Binding?.PropertyName is null || cell.Column.Binding.PropertyName == e.PropertyName || cell.Column.CellTemplate is not null)) cell.RefreshValue();
    }
    internal void ClearForReuse()
    {
        _inputItem = null; _inputRevision = -1;
        _itemSubscription?.Dispose(); _itemSubscription = null;
        _observed = null; Owner = null; ItemIndex = -1; SetValue(IndexKey, -1); Item = null; DataContext = null; SynchronizeSelection(false);
        ReleaseDetails();
        foreach (var cell in _realized.Values) cell.ClearData();
    }
    protected override void OnDispose()
    {
        _inputItem = null; _inputRevision = -1;
        var cleanup = new DrawingNotificationBatch();
        var subscription = _itemSubscription; _itemSubscription = null;
        cleanup.Dispose(subscription);
        _observed = null; Owner = null; cleanup.Run(this, static row => row.ReleaseDetails());
        // These cells/panels are owned, not borrowed. Dispose while still attached:
        // the collection's Disposed subscription then removes the dead node. A
        // detach first would rebind live template parts to fallback resources and
        // inheritance immediately before destroying that same template tree.
        var cells = CellSnapshot; _realized.Clear(); _cellSnapshot = null;
        foreach (var cell in cells) cleanup.Dispose(cell);
        while (_spare.Count > 0) cleanup.Dispose(_spare.Pop());
        cleanup.Dispose(_frozenCells); cleanup.Dispose(_scrollingCells); cleanup.Dispose(_details);
        cleanup.Dispose(_cells); cleanup.Run(this, static row => row.Content = null);
        cleanup.Run(this, static row => row.DisposeBase());
        cleanup.ThrowIfAny();
    }
    private void DisposeBase() => base.OnDispose();
}
