namespace MicroSugar.Mxui.DrawControls;

/// <summary>Immutable, disjoint view-coordinate rectangles. No realized cells are retained.</summary>
public sealed class DrawingDataGridCellSelection
{
    public const int MaximumRanges = 1024;
    public static DrawingDataGridCellSelection Empty { get; } = new(Array.Empty<DrawingDataGridCellRange>());
    public IReadOnlyList<DrawingDataGridCellRange> Ranges { get; }
    public long CellCount { get; }
    public DrawingDataGridCellSelection(IEnumerable<DrawingDataGridCellRange> ranges) : this(Normalize(ranges)) { }
    private DrawingDataGridCellSelection(List<DrawingDataGridCellRange> result)
    {
        if (result.Count > MaximumRanges) throw new ArgumentException("Cell selection fragmentation budget exceeded.");
        Ranges = Array.AsReadOnly(result.OrderBy(range => range.FirstRow).ThenBy(range => range.FirstColumn).ToArray());
        CellCount = Ranges.Sum(range => ((long)range.LastRow - range.FirstRow + 1) * ((long)range.LastColumn - range.FirstColumn + 1));
    }
    private static List<DrawingDataGridCellRange> Normalize(IEnumerable<DrawingDataGridCellRange> ranges)
    {
        if (ranges is null) throw new ArgumentNullException(nameof(ranges));
        var result = new List<DrawingDataGridCellRange>(); var inputs = 0;
        foreach (var range in ranges)
        {
            if (++inputs > MaximumRanges) throw new ArgumentException("Cell selection range budget exceeded.", nameof(ranges));
            var additions = new List<DrawingDataGridCellRange> { range };
            foreach (var existing in result)
            {
                if (additions.Any(item => Intersects(item, existing))) additions = additions.SelectMany(item => Subtract(item, existing)).ToList();
            }
            result.AddRange(additions);
            if (result.Count > MaximumRanges) throw new ArgumentException("Cell selection fragmentation budget exceeded.", nameof(ranges));
        }
        return result;
    }
    public bool Contains(int row, int column)
    {
        foreach (var range in Ranges) { if (range.FirstRow > row) break; if (range.Contains(row, column)) return true; }
        return false;
    }
    public DrawingDataGridCellSelection Add(DrawingDataGridCellRange range)
    {
        var additions = new List<DrawingDataGridCellRange> { range };
        foreach (var existing in Ranges)
        {
            if (additions.Any(item => Intersects(item, existing))) additions = additions.SelectMany(item => Subtract(item, existing)).ToList();
        }
        return new(Ranges.Concat(additions).ToList());
    }
    public DrawingDataGridCellSelection Remove(DrawingDataGridCellRange range) => new(Ranges.SelectMany(item => Subtract(item, range)).ToList());
    private static bool Intersects(DrawingDataGridCellRange left, DrawingDataGridCellRange right)
        => left.FirstRow <= right.LastRow && left.LastRow >= right.FirstRow && left.FirstColumn <= right.LastColumn && left.LastColumn >= right.FirstColumn;
    private static IEnumerable<DrawingDataGridCellRange> Subtract(DrawingDataGridCellRange source, DrawingDataGridCellRange cut)
    {
        var top = Math.Max(source.FirstRow, cut.FirstRow); var bottom = Math.Min(source.LastRow, cut.LastRow);
        var left = Math.Max(source.FirstColumn, cut.FirstColumn); var right = Math.Min(source.LastColumn, cut.LastColumn);
        if (top > bottom || left > right) { yield return source; yield break; }
        if (source.FirstRow < top) yield return new(source.FirstRow, source.FirstColumn, top - 1, source.LastColumn);
        if (bottom < source.LastRow) yield return new(bottom + 1, source.FirstColumn, source.LastRow, source.LastColumn);
        if (source.FirstColumn < left) yield return new(top, source.FirstColumn, bottom, left - 1);
        if (right < source.LastColumn) yield return new(top, right + 1, bottom, source.LastColumn);
    }
}

