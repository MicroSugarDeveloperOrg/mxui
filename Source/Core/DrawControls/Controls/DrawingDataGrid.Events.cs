using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A realized row and the source index it shows.</summary>
public sealed class DataGridRowEventArgs(DrawingDataGridRow row, int index) : EventArgs
{
    public DrawingDataGridRow Row { get; } = row;
    public int Index { get; } = index;
}
/// <summary>A user sort request from a column header; set <see cref="CancelEventArgs.Cancel"/> to keep the current order.</summary>
public sealed class DataGridSortingEventArgs(DrawingDataGridColumn column) : CancelEventArgs
{
    public DrawingDataGridColumn Column { get; } = column;
}

// Standard DataGrid events over Mxui's row realization, header sorting and current cell.
public partial class DrawingDataGrid
{
    /// <summary>A row was realized (or re-bound) for an item; customize the row here.</summary>
    public event EventHandler<DataGridRowEventArgs>? LoadingRow;
    /// <summary>A row is leaving the viewport (it may be recycled for another item).</summary>
    public event EventHandler<DataGridRowEventArgs>? UnloadingRow;
    /// <summary>A column header asked to sort (cancelable).</summary>
    public event EventHandler<DataGridSortingEventArgs>? Sorting;
    /// <summary>The current cell (row or column) changed.</summary>
    public event EventHandler? CurrentCellChanged;

    internal void RaiseLoadingRow(DrawingDataGridRow row, int index) => LoadingRow?.Invoke(this, new DataGridRowEventArgs(row, index));
    internal void RaiseUnloadingRow(DrawingDataGridRow row, int index) => UnloadingRow?.Invoke(this, new DataGridRowEventArgs(row, index));
    internal bool CancelSorting(DrawingDataGridColumn column)
    {
        if (Sorting is not { } handlers) return false;
        var args = new DataGridSortingEventArgs(column);
        handlers(this, args);
        return args.Cancel;
    }

    private (int Row, int Column)? _lastCurrentCell;
    private void CheckCurrentCell()
    {
        var cell = (CurrentRowIndex, CurrentColumnIndex);
        if (_lastCurrentCell == cell) return;
        _lastCurrentCell = cell;
        CurrentCellChanged?.Invoke(this, EventArgs.Empty);
    }
}
