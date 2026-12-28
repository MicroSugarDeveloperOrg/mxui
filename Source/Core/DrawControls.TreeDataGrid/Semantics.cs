using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingTreeDataGridColumnHeadersPresenter : IDrawingSemanticTablePartElement
{
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Row;
    public string? SemanticName => DrawingControlText.Get(this, "Grid.Headers");
    public bool IsSemanticEnabled => IsInputEnabled;
    public IDrawingSemanticTableElement? SemanticTable => _owner;
    public int SemanticRowIndex => -1;
    public int SemanticColumnIndex => -1;
    public bool SemanticIsSelected => false;
    public bool SelectSemantic(bool selected, bool addToSelection = false) => false;
    public bool InvokeSemantic() => false;
}

public partial class DrawingTreeDataGrid : IDrawingSemanticTableElement, IDrawingSemanticTableVersion, IDrawingSemanticVirtualSelection, IDrawingSemanticTemplateItemsOwner, IDrawingSemanticScrollElement
{
    public static readonly BindableProperty<DrawingTreeDataGrid, string?> AutomationNameProperty = BindableProperty<DrawingTreeDataGrid, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.TreeGrid;
    public string? SemanticName => AutomationName;
    public bool IsSemanticEnabled => IsInputEnabled;

    public bool InvokeSemantic() => !IsDisposed && IsVisible && IsInputEnabled && Focus();
    public long SemanticTableVersion => ActiveSource?.Version ?? 0;
    public long SemanticItemsVersion => SemanticTableVersion;
    public bool HidesTemplateItemSemantics => true;
    public int SemanticRowCount => IsDisposed ? 0 : ActiveSource?.Rows.Count ?? 0;
    public int SemanticColumnCount => IsDisposed ? 0 : ActiveSource?.Columns.Count ?? 0;
    public bool SemanticCanSelectMultiple => (EffectiveSelectionMode & DrawingTreeDataGridSelectionMode.Multiple) != 0;
    public bool SemanticIsSelectionRequired => false;
    public int SemanticItemCount => SemanticRowCount;
    public int SemanticFocusedIndex => ActiveSource?.ModelIndexToRowIndex(SelectedIndex) ?? -1;
    public IReadOnlyList<int> SemanticSelectedIndexes => Selection is IDrawingTreeDataGridRowSelection rows ? rows.SelectedIndexes.Select(path => ActiveSource?.ModelIndexToRowIndex(path) ?? -1).Where(index => index >= 0).ToArray() : Selection is IDrawingTreeDataGridCellSelection cells ? cells.SelectedIndexes.Select(cell => ActiveSource?.ModelIndexToRowIndex(cell.RowIndex) ?? -1).Where(index => index >= 0).Distinct().ToArray() : Array.Empty<int>();

    public IDrawingSemanticTableCellElement? GetSemanticCell(int row, int column)
    {
        if (IsDisposed || ActiveSource is not { } source || row < 0 || row >= source.Rows.Count || column < 0 || column >= source.Columns.Count || !source.Columns[column].IsVisible)
            return null;
        BringCellIntoView(column, row);
        UpdateLayout();
        return (TryGetCell(column, row) ?? TryGetRow(row)?.CellsPresenter?.BringIntoView(column)) as IDrawingSemanticTableCellElement;
    }

    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index)
    {
        if (ActiveSource is not { } source || index < 0 || index >= source.Rows.Count)
            return null;
        return BringRowIntoView(source.RowIndexToModelIndex(index)) as IDrawingSemanticSelectionItemElement;
    }

    internal DrawingSemanticHierarchyState Hierarchy(int index)
    {
        if (ActiveSource is not { } source || index < 0 || index >= source.Rows.Count)
            return default;
        var path = source.RowIndexToModelIndex(index);
        var parent = path.Slice(0, Math.Max(0, path.Count - 1));
        var row = source.Rows[index] as TreeGridRowModel;
        return new(path.Count, row is { PositionInSet: > 0 } ? row.PositionInSet : index + 1, row is { SetSize: > 0 } ? row.SetSize : source.Rows.Count, parent.Count > 0 ? source.ModelIndexToRowIndex(parent) : -1);
    }

    public bool TryGetSemanticVirtualItem(int index, out DrawingSemanticVirtualItem item)
    {
        item = default;
        if (IsDisposed || ActiveSource is not { } source || index < 0 || index >= source.Rows.Count)
            return false;
        var row = source.Rows[index];
        var name = source.Columns.FirstOrDefault(column => column is not DrawingTreeDataGridRowHeaderColumn)?.Read(row.Model);
        var expansion = row is TreeGridRowModel tree && tree.HasChildren ? source.IsExpanded(row.ModelIndexPath) ? DrawingSemanticExpansionState.Expanded : DrawingSemanticExpansionState.Collapsed : DrawingSemanticExpansionState.Leaf;
        item = new(Convert.ToString(name) ?? string.Empty, IsInputEnabled, Selection?.RowSelected(row.ModelIndexPath) == true, DrawingSemanticRole.Row, source.IsHierarchical ? Hierarchy(index) : null, source.IsHierarchical ? expansion : null);
        return true;
    }

    public bool SelectSemanticVirtualItem(int index, bool selected, bool addToSelection)
    {
        if (IsDisposed || !IsVisible || !IsInputEnabled || EffectiveSelectionMode == DrawingTreeDataGridSelectionMode.None || ActiveSource is not { } source || index < 0 || index >= source.Rows.Count || addToSelection && !SemanticCanSelectMultiple)
            return false;
        var path = source.RowIndexToModelIndex(index);
        var was = Selection?.RowSelected(path) == true;
        if (selected)
            Select(Math.Max(0, _currentColumn), path, false, addToSelection && !was);
        else if (was)
        {
            if (Selection?.SingleSelect == true)
                Selection.Clear();
            else
                Select(Math.Max(0, _currentColumn), path, false, true);
        }

        return Selection?.RowSelected(path) == selected;
    }

    public bool RealizeSemanticVirtualItem(int index) => ActiveSource is { } source && index >= 0 && index < source.Rows.Count && BringRowIntoView(source.RowIndexToModelIndex(index))is not null;
    public bool ExpandSemanticVirtualItem(int index, bool expanded)
    {
        if (!IsInputEnabled || IsDisposed || ActiveSource is not { IsHierarchical: true } source || index < 0 || index >= source.Rows.Count)
            return false;
        var path = source.RowIndexToModelIndex(index);
        if (expanded)
            source.Expand(path);
        else
            source.Collapse(path);
        return source.IsExpanded(path) == expanded;
    }

    public bool SetSemanticSelectionAll(bool selected)
    {
        if (!IsInputEnabled || IsDisposed || selected && !SemanticCanSelectMultiple)
            return false;
        if (selected)
            Selection?.SelectAll();
        else
            Selection?.Clear();
        return true;
    }

    public DrawingSemanticScrollState SemanticScrollState => Scroll?.SemanticScrollState ?? default;

    public bool SetSemanticScrollPercent(double horizontal, double vertical) => Scroll?.SetSemanticScrollPercent(horizontal, vertical) == true;
    public bool ScrollSemantic(DrawingSemanticScrollAmount horizontal, DrawingSemanticScrollAmount vertical) => Scroll?.ScrollSemantic(horizontal, vertical) == true;
    internal bool SelectSemanticCell(DrawingTreeDataGridCell cell, bool selected, bool add)
    {
        if (!cell.IsSemanticLeaseCurrent || !IsInputEnabled || !IsVisible || EffectiveSelectionMode == DrawingTreeDataGridSelectionMode.None || add && !SemanticCanSelectMultiple)
            return false;
        var current = cell.IsEffectivelySelected;
        if (selected)
        {
            _currentColumn = cell.ColumnIndex;
            Select(cell.ColumnIndex, cell.Row!.ModelIndexPath, false, add && !current);
        }
        else if (current)
        {
            if (Selection?.SingleSelect == true)
                Selection.Clear();
            else
                Select(cell.ColumnIndex, cell.Row!.ModelIndexPath, false, true);
        }

        return cell.IsEffectivelySelected == selected;
    }
    internal bool IsCurrentSemanticCell(int row, int column) => column == _currentColumn && row == SemanticFocusedIndex;
}

public partial class DrawingTreeDataGridCell : IDrawingSemanticTableCellValidation, IDrawingSemanticVisibility, IDrawingSemanticTraversalBoundary
{
    public bool IsSemanticVisible => Owner?.ActiveSource?.Columns.ElementAtOrDefault(ColumnIndex)is { } outer && ReferenceEquals(outer, Column);
    public bool HasSemanticDescendants => IsEditing || this is DrawingTreeDataGridExpanderCell { InnerCell.IsEditing: true } || Column?.ValueColumn is DrawingTreeDataGridTemplateColumn;
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Cell;
    public string? SemanticName => SemanticValue;
    public bool IsSemanticEnabled => IsInputEnabled;

    public bool InvokeSemantic() => SelectSemantic(true);
    public IDrawingSemanticTableElement? SemanticTable => Owner;
    public int SemanticRowIndex => RowIndex;
    public int SemanticColumnIndex => ColumnIndex;
    public bool SemanticIsSelected => IsEffectivelySelected;

    public bool SelectSemantic(bool selected, bool addToSelection = false) => Owner?.SelectSemanticCell(this, selected, addToSelection) == true;
    public string SemanticValue => IsEditing ? EditText : PresentationContext.Text;
    public bool SemanticIsReadOnly => Column?.CanEdit != true;
    internal bool IsSemanticLeaseCurrent => Owner is { IsDisposed: false } owner && Row is { } row && owner.ActiveSource is { } source && RowIndex >= 0 && RowIndex < source.Rows.Count && source.RowIndexToModelIndex(RowIndex) == row.ModelIndexPath && source.TryModel(row.ModelIndexPath, out var model) && DrawingTreeDataGridSelectionModel.SameModel(model, row.Model) && ColumnIndex >= 0 && ColumnIndex < source.Columns.Count && (ReferenceEquals(source.Columns[ColumnIndex], Column) || source.Columns[ColumnIndex] is DrawingTreeDataGridHierarchicalExpanderColumn expander && ReferenceEquals(expander.Inner, Column));
    public bool SemanticIsCurrent => IsSemanticLeaseCurrent && Owner!.IsCurrentSemanticCell(RowIndex, ColumnIndex);

    string? IDrawingSemanticTableCellValidation.GetSemanticEditError(IDrawingTextEditorPart editor) =>
        IsEditing && ValidationError is { } error && IsSemanticLeaseCurrent &&
        ReferenceEquals(FindEditor(this), editor) ? error : null;

    public bool SetSemanticValue(string value)
    {
        if (!IsSemanticLeaseCurrent || SemanticIsReadOnly || Owner is not { } owner)
            return false;
        if (this is DrawingTreeDataGridCheckBoxCell check && bool.TryParse(value, out var flag))
        {
            check.Value = flag;
            return check.Value == flag;
        }

        if (!owner.BeginEdit(ColumnIndex, RowIndex))
            return false;
        owner.EditingCell!.EditText = value;
        return owner.CommitEdit();
    }
}

public partial class DrawingTreeDataGridRow : IDrawingSemanticTablePartElement, IDrawingSemanticHierarchyElement, IDrawingSemanticExpandCollapseElement
{
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Row;
    public string? SemanticName => Owner?.TryGetSemanticVirtualItem(RowIndex, out var item) == true ? item.Name : null;
    public bool IsSemanticEnabled => IsInputEnabled;

    public bool InvokeSemantic() => SelectSemantic(true);
    public IDrawingSemanticTableElement? SemanticTable => Owner;
    public int SemanticRowIndex => RowIndex;
    public int SemanticColumnIndex => -1;
    public bool SemanticIsSelected => IsSelected;

    public bool SelectSemantic(bool selected, bool addToSelection = false) => Owner?.SelectSemanticVirtualItem(RowIndex, selected, addToSelection) == true;
    public IDrawingSemanticSelectionElement? SemanticSelectionOwner => Owner;
    public int SemanticItemIndex => RowIndex;
    public DrawingSemanticHierarchyState SemanticHierarchyState => Owner?.Hierarchy(RowIndex) ?? default;
    public DrawingSemanticExpansionState SemanticExpansionState => RowModel is TreeGridRowModel { HasChildren: true } tree ? tree.IsExpanded ? DrawingSemanticExpansionState.Expanded : DrawingSemanticExpansionState.Collapsed : DrawingSemanticExpansionState.Leaf;

    public bool SetSemanticExpanded(bool expanded) => Owner?.ExpandSemanticVirtualItem(RowIndex, expanded) == true;
}
