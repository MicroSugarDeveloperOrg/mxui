using System.ComponentModel;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Handler-free table. Row selection is independent of realized cells.</summary>
public interface IDrawingDataGrid : IDrawingListBox
{
    DrawingDataGridColumnCollection Columns { get; }
    double RowHeight { get; set; }
    double ColumnHeaderHeight { get; set; }
    bool IsReadOnly { get; set; }
    bool CanUserSortColumns { get; set; }
    bool CanUserFilterColumns { get; set; }
    IReadOnlyList<DrawingDataGridColumnFilter> ColumnFilters { get; }
    void SetColumnFilters(IEnumerable<DrawingDataGridColumnFilter> filters);
    void SetColumnFilter(DrawingDataGridColumn column, DrawingDataGridColumnFilter? filter);
    void ClearColumnFilters();
    event EventHandler<DrawingDataGridFilterRequestedEventArgs>? ColumnFilterRequested;
    bool CanUserResizeColumns { get; set; }
    bool CanUserReorderColumns { get; set; }
    int FrozenColumnCount { get; set; }
    IReadOnlyList<DrawingDataGridSortDescription> SortDescriptions { get; }
    Brush? Foreground { get; set; }
    int CurrentColumnIndex { get; set; }
    int CurrentRowIndex { get; }
    bool IsEditing { get; }
    int RealizedRowCount { get; }
    int RealizedCellCount { get; }
    string? EditError { get; }
    event EventHandler? CellEditEnded;
    Predicate<object?>? Filter { get; }
    IReadOnlyList<DrawingDataGridGroupDescription> GroupDescriptions { get; }
    IReadOnlyList<DrawingDataGridGroup> Groups { get; }
    DrawingDataGridSelectionUnit SelectionUnit { get; set; }
    DrawingDataGridCellRange? SelectedCellRange { get; }
    IDrawingDataTemplate? RowDetailsTemplate { get; set; }
    double RowDetailsHeight { get; set; }
    bool AutoRowHeight { get; set; }
    Func<object?, double>? RowHeightSelector { get; set; }
    bool IsRowEditing { get; }
    event EventHandler<DrawingDataGridCellEditEventArgs>? BeginningEdit;
    event EventHandler<DrawingDataGridCellEditEventArgs>? PreparingCellForEdit;
    event EventHandler<DrawingDataGridCellEditEventArgs>? CellEditEnding;
    event EventHandler? SelectedCellsChanged;
    event EventHandler<DrawingDataGridColumnReorderingEventArgs>? ColumnReordering;
    event EventHandler<DrawingDataGridColumnReorderingEventArgs>? ColumnReordered;
    void SetFilter(Predicate<object?>? filter);
    void GroupBy(IEnumerable<DrawingDataGridGroupDescription> descriptions);
    void ConfigureView(Predicate<object?>? filter, IEnumerable<DrawingDataGridGroupDescription>? groups);
    void SetGroupExpanded(DrawingDataGridGroup group, bool expanded);
    void SetGroupsExpanded(IEnumerable<DrawingDataGridGroup> groups, bool expanded);
    void SelectCells(int row, int column, int endRow, int endColumn);
    string CopySelectionText(bool includeHeaders = false);
    Task<bool> CopyAsync(bool includeHeaders = false);
    Task<bool> PasteAsync();
    DrawingDataGridPasteResult PasteText(string text, int startRow, int startColumn);
    void Export(System.IO.TextWriter writer, bool selectedOnly = false, bool includeHeaders = true, char delimiter = ',', bool formatted = true, CancellationToken cancellationToken = default);
    bool ReorderColumn(int oldIndex, int newIndex);
    bool BeginRowEdit();
    bool CommitRowEdit();
    bool CancelRowEdit();
    void SetRowDetailsExpanded(int row, bool expanded);
    bool IsRowDetailsExpanded(int row);
    void RefreshRowHeights();
    bool BeginEdit();
    bool CommitEdit();
    void CancelEdit();
    void SortBy(DrawingDataGridColumn? column, ListSortDirection direction = ListSortDirection.Ascending);
    void SortByColumns(IEnumerable<DrawingDataGridSortDescription> descriptions);
    void ScrollIntoView(int rowIndex, int columnIndex);
    void ScrollTo(double horizontalOffset, double verticalOffset);
}

/// <summary>Optional multi-rectangle extension; existing third-party table implementations remain compatible.</summary>
public interface IDrawingDataGridMultiSelection
{
    DrawingDataGridCellSelection CellSelection { get; set; }
    IReadOnlyList<DrawingDataGridCellRange> SelectedCellRanges { get; }
    void SetCellRanges(IEnumerable<DrawingDataGridCellRange> ranges);
    void AddCellRange(DrawingDataGridCellRange range);
    void RemoveCellRange(DrawingDataGridCellRange range);
    DrawingDataGridPasteResult PasteSelectionText(string text);
}

public interface IDrawingDataGridCell : IDrawingContentControl
{
    int RowIndex { get; }
    int ColumnIndex { get; }
    DrawingDataGridColumn? Column { get; }
    bool IsCurrent { get; }
    bool IsEditing { get; }
    bool HasError { get; }
    bool IsCellSelected { get; }
}

/// <summary>Statically compiled or explicitly supplied access. No member reflection.</summary>
public interface IDrawingDataGridValueAccessor
{
    string? PropertyName { get; }
    bool CanWrite { get; }
    object? Read(object? item);
    int Compare(object? left, object? right);
    string Format(object? value, string? format, System.Globalization.CultureInfo culture);
    bool TryWrite(object? item, string text, System.Globalization.CultureInfo culture, out string? error);
}

/// <summary>Optional typed parsing/raw restoration for batch validation and row transactions.</summary>
public interface IDrawingDataGridValueWriter
{
    bool TryParse(string text, System.Globalization.CultureInfo culture, out object? value, out string? error);
    bool TrySetValue(object? item, object? value, out string? error);
}

/// <summary>Optional statically declared nested-path observation. The row owns the root subscription.</summary>
public interface IDrawingDataGridValuePathAccessor
{
    IReadOnlyList<DrawingDataGridBindingPathSegment>? Path { get; }
}

[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingDataGridBindingPathSegment
{
    public string PropertyName { get; }
    public Func<object, object?> Read { get; }
    public DrawingDataGridBindingPathSegment(string propertyName, Func<object, object?> read)
    { PropertyName = propertyName ?? throw new ArgumentNullException(nameof(propertyName)); Read = read ?? throw new ArgumentNullException(nameof(read)); }
}
