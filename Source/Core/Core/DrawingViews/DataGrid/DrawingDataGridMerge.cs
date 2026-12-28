namespace MicroSugar.Mxui.DrawControls;

/// <summary>Positional rectangle in the CURRENT data view. The top-left cell owns the value and editor.</summary>
public sealed class DrawingDataGridMerge
{
    public int Row { get; }
    public int Column { get; }
    public int RowSpan { get; }
    public int ColumnSpan { get; }
    public int LastRow => Row + RowSpan - 1;
    public int LastColumn => Column + ColumnSpan - 1;
    public DrawingDataGridMerge(int row, int column, int rowSpan = 1, int columnSpan = 1)
    {
        if (row < 0 || column < 0 || rowSpan < 1 || columnSpan < 1 || (long)row + rowSpan > int.MaxValue || (long)column + columnSpan > int.MaxValue || rowSpan == 1 && columnSpan == 1) throw new ArgumentOutOfRangeException(nameof(row));
        Row = row; Column = column; RowSpan = rowSpan; ColumnSpan = columnSpan;
    }
    public bool Contains(int row, int column) => row >= Row && row <= LastRow && column >= Column && column <= LastColumn;
}
/// <summary>Optional semantic extension; ordinary cells need not implement it.</summary>
public interface IDrawingSemanticSpannedCell : IDrawingSemanticTableCellElement
{
    int SemanticRowSpan { get; }
    int SemanticColumnSpan { get; }
}

/// <summary>Optional capability for third-party viewports. Read region metadata through IDrawingDataGridSpansContext.</summary>
public interface IDrawingDataGridSpansPresenter : IDrawingDataGridPresenter
{
    bool SupportsMergedCells { get; }
    bool SupportsHeaderGroups { get; }
}
public interface IDrawingDataGridSpansContext : IDrawingDataGridPresentationContext
{
    IReadOnlyList<DrawingDataGridMerge> MergedCells { get; }
    DrawingDataGridMerge? GetMerge(int row, int column);
    int HeaderGroupDepth { get; }
    /// <summary>Height of the column header level (the bottom level); see <see cref="GetHeaderLevelHeight"/> for others.</summary>
    double HeaderLevelHeight { get; }
    /// <summary>Top of header level <paramref name="level"/> (0 is the top group level, HeaderGroupDepth the column headers).</summary>
    double GetHeaderLevelTop(int level);
    /// <summary>Height of header level <paramref name="level"/>; levels size independently.</summary>
    double GetHeaderLevelHeight(int level);
}

/// <summary>A visible body band of one logical merge; group headers and row details are excluded.
/// Every band borrows the original top-left value. Coordinates are unscrolled body DIP.</summary>
public readonly struct DrawingDataGridMergeFragment
{
    public int FirstRow { get; }
    public int LastRow { get; }
    public double Top { get; }
    public double Height { get; }
    public DrawingDataGridMergeFragment(int firstRow, int lastRow, double top, double height)
    { FirstRow = firstRow; LastRow = lastRow; Top = top; Height = height; }
}

/// <summary>Optional advanced layout query; existing simple span presenters remain source compatible.</summary>
public interface IDrawingDataGridMergeLayoutContext : IDrawingDataGridSpansContext
{
    IReadOnlyList<DrawingDataGridMergeFragment> GetMergeFragments(DrawingDataGridMerge merge);
    bool IsRowLoaded(int row);
}

/// <summary>Optional ownership check for multiple live visual bands of the same logical cell.</summary>
public interface IDrawingDataGridFragmentPresenter : IDrawingDataGridSpansPresenter
{
    bool ContainsPresentedCell(IDrawingDataGridCellPresentation cell);
}
