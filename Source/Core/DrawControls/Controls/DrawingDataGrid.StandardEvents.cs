namespace MicroSugar.Mxui.DrawControls;

/// <summary>Whether a row edit is being committed or cancelled (standard DataGridEditAction).</summary>
public enum DataGridEditAction { Cancel, Commit }

/// <summary>A row edit is about to end; setting Cancel keeps the row in edit mode.</summary>
public sealed class DataGridRowEditEndingEventArgs(object? item, int index, DataGridEditAction editAction) : EventArgs
{
    public object? Item { get; } = item;
    public int RowIndex { get; } = index;
    public DataGridEditAction EditAction { get; } = editAction;
    public bool Cancel { get; set; }
}

/// <summary>A row edit ended with <see cref="EditAction"/>.</summary>
public sealed class DataGridRowEditEndedEventArgs(object? item, int index, DataGridEditAction editAction) : EventArgs
{
    public object? Item { get; } = item;
    public int RowIndex { get; } = index;
    public DataGridEditAction EditAction { get; } = editAction;
}

/// <summary>A row's details element was created, released, or changed visibility.</summary>
public sealed class DataGridRowDetailsEventArgs(DrawingDataGridRow? row, int index, IDrawingElement? detailsElement, bool isVisible = true) : EventArgs
{
    public DrawingDataGridRow? Row { get; } = row;
    public int RowIndex { get; } = index;
    public IDrawingElement? DetailsElement { get; } = detailsElement;
    public bool IsVisible { get; } = isVisible;
}

/// <summary>A column event (standard DataGridColumnEventArgs).</summary>
public sealed class DataGridColumnEventArgs(DrawingDataGridColumn column) : EventArgs
{
    public DrawingDataGridColumn Column { get; } = column;
}

/// <summary>A pointer press on a cell (standard DataGridCellPointerPressedEventArgs).</summary>
public sealed class DataGridCellPointerPressedEventArgs(DrawingDataGridCell cell, int rowIndex, DrawingDataGridColumn? column, DrawingRoutedPointerEventArgs pointer) : EventArgs
{
    public DrawingDataGridCell Cell { get; } = cell;
    public int RowIndex { get; } = rowIndex;
    public DrawingDataGridColumn? Column { get; } = column;
    public DrawingRoutedPointerEventArgs PointerPressedEventArgs { get; } = pointer;
}

// Standard DataGrid notifications over Mxui's row editing, details, reordering and scroll bars.
public partial class DrawingDataGrid
{
    public event EventHandler<DataGridRowEditEndingEventArgs>? RowEditEnding;
    public event EventHandler<DataGridRowEditEndedEventArgs>? RowEditEnded;
    public event EventHandler<DataGridRowDetailsEventArgs>? LoadingRowDetails;
    public event EventHandler<DataGridRowDetailsEventArgs>? UnloadingRowDetails;
    public event EventHandler<DataGridRowDetailsEventArgs>? RowDetailsVisibilityChanged;
    public event EventHandler<DataGridColumnEventArgs>? ColumnDisplayIndexChanged;
    public event EventHandler<DataGridCellPointerPressedEventArgs>? CellPointerPressed;
    public event EventHandler<ScrollEventArgs>? HorizontalScroll;
    public event EventHandler<ScrollEventArgs>? VerticalScroll;

    private bool RaiseRowEditEnding(DataGridEditAction action)
    {
        if (!IsRowEditing || RowEditEnding is null) return true;
        var args = new DataGridRowEditEndingEventArgs(_rowEditItem, _rowEditIndex, action);
        RowEditEnding.Invoke(this, args);
        return !args.Cancel;
    }
    private void RaiseRowEditEnded(object? item, int index, DataGridEditAction action)
        => RowEditEnded?.Invoke(this, new DataGridRowEditEndedEventArgs(item, index, action));
    internal void RaiseLoadingRowDetails(DrawingDataGridRow row, IDrawingElement details)
        => LoadingRowDetails?.Invoke(this, new DataGridRowDetailsEventArgs(row, row.ItemIndex, details));
    internal void RaiseUnloadingRowDetails(DrawingDataGridRow row, IDrawingElement details)
        => UnloadingRowDetails?.Invoke(this, new DataGridRowDetailsEventArgs(row, row.ItemIndex, details, false));
    internal void RaiseCellPointerPressed(DrawingDataGridCell cell, DrawingRoutedPointerEventArgs pointer)
        => CellPointerPressed?.Invoke(this, new DataGridCellPointerPressedEventArgs(cell, cell.RowIndex, cell.Column, pointer));
    private void RaiseColumnDisplayIndexChanged(int first, int last)
    {
        if (ColumnDisplayIndexChanged is null) return;
        for (var index = Math.Min(first, last); index <= Math.Max(first, last) && index < Columns.Count; index++)
            ColumnDisplayIndexChanged.Invoke(this, new DataGridColumnEventArgs(Columns[index]));
    }
    private void HorizontalBarScrolled(object? sender, ScrollEventArgs e) => HorizontalScroll?.Invoke(this, e);
    private void VerticalBarScrolled(object? sender, ScrollEventArgs e) => VerticalScroll?.Invoke(this, e);
}

/// <summary>One copied cell (standard DataGridClipboardCellContent); Content can be replaced before it is written.</summary>
public readonly struct DataGridClipboardCellContent(object? item, DrawingDataGridColumn column, string? content)
{
    public object? Item { get; } = item;
    public DrawingDataGridColumn Column { get; } = column;
    public string? Content { get; } = content;
}

/// <summary>A row about to be copied to the clipboard; edit <see cref="ClipboardRowContent"/> to change what is written.</summary>
public sealed class DataGridRowClipboardEventArgs(object? item, bool isColumnHeadersRow, IEnumerable<DataGridClipboardCellContent> content) : EventArgs
{
    public object? Item { get; } = item;
    public bool IsColumnHeadersRow { get; } = isColumnHeadersRow;
    public List<DataGridClipboardCellContent> ClipboardRowContent { get; } = content.ToList();
}

public partial class DrawingDataGrid
{
    /// <summary>Raised per row (and for the header row) while copying selection text to the clipboard.</summary>
    public event EventHandler<DataGridRowClipboardEventArgs>? CopyingRowClipboardContent;
}

/// <summary>A group header row was realized or released (standard DataGridRowGroupHeaderEventArgs).</summary>
public sealed class DataGridRowGroupHeaderEventArgs(DrawingDataGridRowGroupHeader header) : EventArgs
{
    public DrawingDataGridRowGroupHeader RowGroupHeader { get; } = header;
}

public partial class DrawingDataGrid
{
    public event EventHandler<DataGridRowGroupHeaderEventArgs>? LoadingRowGroup;
    public event EventHandler<DataGridRowGroupHeaderEventArgs>? UnloadingRowGroup;
    internal void RaiseLoadingRowGroup(DrawingDataGridRowGroupHeader header) => LoadingRowGroup?.Invoke(this, new DataGridRowGroupHeaderEventArgs(header));
    internal void RaiseUnloadingRowGroup(DrawingDataGridRowGroupHeader header) => UnloadingRowGroup?.Invoke(this, new DataGridRowGroupHeaderEventArgs(header));
}
