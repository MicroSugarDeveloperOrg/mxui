using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDataGrid
{
    public static readonly BindableProperty<DrawingDataGrid, DrawingDataGridCellSelection> CellSelectionProperty =
        BindableProperty<DrawingDataGrid, DrawingDataGridCellSelection>.Create(nameof(CellSelection), DrawingDataGridCellSelection.Empty,
            validateValue: static (_, value) => value is not null,
            propertyChanged: static (grid, _, _) => { if (!grid._publishingCellSelection) { grid._cellSelectionPending = true; grid.InvalidateMeasure(); } },
            defaultBindingMode: BindingMode.TwoWay);
    /// <summary>Immutable MVVM selection in current view coordinates. Invalidated when the view changes.</summary>
    public DrawingDataGridCellSelection CellSelection { get => GetValue(CellSelectionProperty); set => SetValue(CellSelectionProperty, value); }
    public IReadOnlyList<DrawingDataGridCellRange> SelectedCellRanges => _cellSelection.Ranges;
    private DrawingDataGridCellSelection _cellSelection = DrawingDataGridCellSelection.Empty;
    private DrawingDataGridCellSelection _dragBaseSelection = DrawingDataGridCellSelection.Empty;
    private DrawingDataGridCellSelection _activeBaseSelection = DrawingDataGridCellSelection.Empty;
    private bool _publishingCellSelection, _cellSelectionPending, _settingCellSelection, _dragRemoveSelection;
    private void ApplyCellSelectionDeclarations()
    {
        if (!_cellSelectionPending || Rows.Count == 0 || Columns.Count == 0) return;
        var declaration = CellSelection;
        var ranges = declaration.Ranges.Select(CheckedCellRange).ToArray();
        _cellSelectionPending = false;
        var active = ranges.Length == 0 ? (DrawingDataGridCellRange?)null : ranges[ranges.Length - 1];
        CommitCellSelection(new(ranges), active);
        _activeBaseSelection = active is { } area ? _cellSelection.Remove(area) : DrawingDataGridCellSelection.Empty;
        if (active is { } anchor) { _cellAnchorRow = anchor.FirstRow; _cellAnchorColumn = anchor.FirstColumn; }
    }
    private DrawingDataGridCellRange CheckedCellRange(DrawingDataGridCellRange range)
    {
        if (range.LastRow >= Rows.Count || range.LastColumn >= Columns.Count) throw new ArgumentOutOfRangeException(nameof(range), "Cell selection is outside the current view.");
        return ExpandMergedRange(range);
    }
    private void PublishCellSelection()
    {
        if (_cellSelectionPending) return;
        _publishingCellSelection = true;
        try { CellSelection = _cellSelection; }
        finally { _publishingCellSelection = false; }
    }
    public void SetCellRanges(IEnumerable<DrawingDataGridCellRange> ranges)
    {
        if (ranges is null) throw new ArgumentNullException(nameof(ranges));
        var selection = new DrawingDataGridCellSelection(ranges.Select(CheckedCellRange));
        CommitCellSelection(selection, selection.Ranges.Count == 0 ? null : selection.Ranges[selection.Ranges.Count - 1]);
        _activeBaseSelection = SelectedCellRange is { } area ? _cellSelection.Remove(area) : DrawingDataGridCellSelection.Empty;
        if (SelectedCellRange is { } anchor) { _cellAnchorRow = anchor.FirstRow; _cellAnchorColumn = anchor.FirstColumn; }
    }
    public void AddCellRange(DrawingDataGridCellRange range)
    { range = CheckedCellRange(range); var previous = _cellSelection; CommitCellSelection(previous.Add(range), range); _activeBaseSelection = previous; _cellAnchorRow = range.FirstRow; _cellAnchorColumn = range.FirstColumn; }
    public void RemoveCellRange(DrawingDataGridCellRange range)
    {
        range = CheckedCellRange(range); var selection = _cellSelection.Remove(range);
        CommitCellSelection(selection, selection.Ranges.Count == 0 ? null : selection.Ranges[selection.Ranges.Count - 1]);
        _activeBaseSelection = SelectedCellRange is { } area ? _cellSelection.Remove(area) : DrawingDataGridCellSelection.Empty;
    }
    private void CommitCellSelection(DrawingDataGridCellSelection selection, DrawingDataGridCellRange? active, int? cursorRow = null, int? cursorColumn = null)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingDataGrid));
        if (IsEditing && !CommitEdit()) { _cellSelectionPending = false; PublishCellSelection(); return; }
        _cellSelectionPending = false;
        using var update = DrawingUpdates.Begin(this);
        _settingCellSelection = true;
        try { SelectionUnit = DrawingDataGridSelectionUnit.Cell; }
        finally { _settingCellSelection = false; }
        if (active is { } range)
        {
            RestoreSelectionIndexes(new[] { cursorRow ?? range.LastRow }); if (IsDisposed) return;
            CurrentColumnIndex = cursorColumn ?? range.LastColumn; if (IsDisposed) return;
            MoveSelectionCursor(cursorRow ?? range.LastRow); if (IsDisposed) return;
        }
        if (_cellSelection.Ranges.SequenceEqual(selection.Ranges) && Nullable.Equals(SelectedCellRange, active)) return;
        _cellSelection = selection; SelectedCellRange = active; _selectionRevision++;
        SynchronizeContainers(); NotifyCellRangeChanged();
    }
    private void BeginCellSelectionGesture(int row, int column, bool extend, bool additive)
    {
        var anchorRow = extend && _cellAnchorRow >= 0 ? _cellAnchorRow : row;
        var anchorColumn = extend && _cellAnchorColumn >= 0 ? _cellAnchorColumn : column;
        _dragBaseSelection = extend && SelectedCellRange is not null ? _activeBaseSelection : additive ? _cellSelection : DrawingDataGridCellSelection.Empty;
        _activeBaseSelection = _dragBaseSelection;
        _dragRemoveSelection = additive && !extend && _cellSelection.Contains(row, column);
        _cellAnchorRow = anchorRow; _cellAnchorColumn = anchorColumn;
        UpdateCellSelectionGesture(row, column);
    }
    private void UpdateCellSelectionGesture(int row, int column)
    {
        var range = CheckedCellRange(new(_cellAnchorRow, _cellAnchorColumn, row, column));
        var selection = _dragRemoveSelection ? _dragBaseSelection.Remove(range) : _dragBaseSelection.Add(range);
        CommitCellSelection(selection, _dragRemoveSelection ? selection.Ranges.Count == 0 ? null : selection.Ranges[selection.Ranges.Count - 1] : range, row, column);
        if (_dragRemoveSelection) _activeBaseSelection = SelectedCellRange is { } active ? selection.Remove(active) : DrawingDataGridCellSelection.Empty;
    }
    private DrawingDataGridCellRange? CellSelectionBounds => SelectedCellRanges.Count == 0 ? null : new(
        SelectedCellRanges.Min(range => range.FirstRow), SelectedCellRanges.Min(range => range.FirstColumn),
        SelectedCellRanges.Max(range => range.LastRow), SelectedCellRanges.Max(range => range.LastColumn));
}
