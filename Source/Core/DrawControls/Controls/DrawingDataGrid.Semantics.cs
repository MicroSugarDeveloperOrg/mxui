using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDataGrid : IDrawingSemanticTableVersion
{
    private long _semanticTableVersion;
    public long SemanticTableVersion => _semanticTableVersion;

    private void AdvanceTableRevision()
    {
        _dataRevision++;
        _semanticTableVersion++;
    }
    public new static readonly BindableProperty<DrawingDataGrid, string?> AutomationNameProperty =
        BindableProperty<DrawingDataGrid, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public new string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.DataGrid;
    public override string? SemanticName => AutomationName;
    public override bool IsSemanticEnabled => IsInputEnabled;
    public int SemanticRowCount => Rows.Count;
    public int SemanticColumnCount => Columns.Count;
    public override bool SemanticCanSelectMultiple => SelectionUnit == DrawingDataGridSelectionUnit.Cell || (SelectionMode & SelectionMode.Multiple) != 0;
    public override bool InvokeSemantic() => !IsDisposed && IsInputEnabled && Focus();
    public IDrawingSemanticTableCellElement? GetSemanticCell(int row, int column)
    {
        if (IsDisposed || row < 0 || row >= Rows.Count || column < 0 || column >= Columns.Count || !Columns[column].IsVisible) return null;
        if (GetMerge(row,column) is { } merge) { row = merge.Row; column = merge.Column; }
        ScrollIntoView(row, column);
        var cell = _part?.FindPresentedCell(row, column);
        return cell is not null && IsActiveCell(cell) ? cell : null;
    }
    internal bool SelectSemanticCell(int row, int column, bool selected, bool add)
    {
        if (IsDisposed || !IsInputEnabled || row < 0 || row >= Rows.Count || column >= Columns.Count || column >= 0 && !Columns[column].IsVisible) return false;
        if (column >= 0 && GetMerge(row,column) is { } merge) { row = merge.Row; column = merge.Column; }
        if (IsEditing && !CommitEdit()) return false;
        if (SelectionUnit == DrawingDataGridSelectionUnit.Cell && column >= 0)
        {
            if (selected)
            {
                if (add) AddCellRange(new(row, column, row, column));
                else SelectCells(row, column, row, column);
                CurrentColumnIndex = column; MoveSelectionCursor(row); ScrollIntoView(row, column); Focus();
            }
            else if (_cellSelection.Contains(row, column)) RemoveCellRange(new(row, column, row, column));
            return true;
        }
        using var update = DrawingUpdates.Begin(this);
        if (column >= 0) CurrentColumnIndex = column;
        if (selected)
        {
            if (!add) RestoreSelectionIndexes(new[] { row });
            else if (!IsIndexSelected(row)) SetItemSelected(row, true);
            MoveSelectionCursor(row); ScrollIntoView(row); Focus();
        }
        else if (IsIndexSelected(row)) SetItemSelected(row, false);
        SynchronizeContainers();
        return true;
    }
    internal bool SetSemanticCellValue(IDrawingDataGridCellPresentation cell, string value)
    {
        if (!IsActiveCell(cell)) return false;
        if (!ReferenceEquals(_editingCell, cell) && (!SelectSemanticCell(cell.RowIndex, cell.ColumnIndex, true, false) || !BeginEdit())) return false;
        if (_editContext is not { } context) return false;
        context.Text = value;
        if (cell.Column?.CellEditingTemplate is null && _editor is { } editor) editor.Text = value;
        return CommitEdit();
    }
    internal string? SemanticEditValue(IDrawingDataGridCellPresentation cell) => ReferenceEquals(_editingCell, cell) ? cell.Column?.CellEditingTemplate is null ? _editor?.Text : _editContext?.Text : null;
}
