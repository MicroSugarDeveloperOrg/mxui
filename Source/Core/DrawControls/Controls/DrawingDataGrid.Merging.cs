namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDataGrid
{
    private IReadOnlyList<DrawingDataGridMerge> _mergedCells = Array.Empty<DrawingDataGridMerge>();
    private readonly Dictionary<int, List<DrawingDataGridMerge>> _mergeRows = new();
    public IReadOnlyList<DrawingDataGridMerge> MergedCells => _mergedCells;
    public event EventHandler? MergedCellsChanged;
    private int? _headerDepth;
    public int HeaderGroupDepth => _headerDepth ??= Columns.Where(column => column.IsVisible).Select(column => column.HeaderGroups.Count).DefaultIfEmpty().Max();
    public double TotalColumnHeaderHeight => ShowsColumnHeaders ? GetColumnHeaderLevelTop(HeaderGroupDepth) + ActualColumnHeaderHeight : 0;
    /// <summary>Atomic replacement. Source/projection/column/frozen changes retire positional merges; reapply for the new view.</summary>
    public void SetMergedCells(IEnumerable<DrawingDataGridMerge> regions)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingDataGrid));
        if (_part is not null && _part is not IDrawingDataGridSpansPresenter { SupportsMergedCells: true }) throw new NotSupportedException("This template presenter does not support merged cells.");
        var copy = (regions ?? throw new ArgumentNullException(nameof(regions))).Take(4097).ToArray();
        if (copy.Length > 4096) throw new ArgumentException("Merge region budget exceeded.");
        var index = new Dictionary<int, List<DrawingDataGridMerge>>(); long indexedRows = 0;
        foreach (var region in copy)
        {
            if (region is null || region.LastRow >= Rows.Count || region.LastColumn >= Columns.Count) throw new ArgumentException("Merge outside the current data view.");
            if ((indexedRows += region.RowSpan) > 1000000) throw new ArgumentException("Merge index budget exceeded.");
            var firstFrozen = Columns.Take(region.Column).Count(column => column.IsVisible) < FrozenColumnCount;
            for (var column = region.Column; column <= region.LastColumn; column++)
                if (!Columns[column].IsVisible || (Columns.Take(column).Count(item => item.IsVisible) < FrozenColumnCount) != firstFrozen) throw new ArgumentException("Merge cannot cross a hidden column or frozen boundary.");
            for (var row = region.Row; row <= region.LastRow; row++)
            {
                if (!index.TryGetValue(row, out var list)) index.Add(row, list = new());
                if (list.Any(other => other.Column <= region.LastColumn && other.LastColumn >= region.Column)) throw new ArgumentException("Overlapping merge regions.");
                list.Add(region);
            }
        }
        _mergeDeclarationsPending = false;
        CancelEdit(); _mergedCells = Array.AsReadOnly(copy); _mergeRows.Clear(); foreach (var pair in index) { pair.Value.Sort((left,right) => left.Column.CompareTo(right.Column)); _mergeRows.Add(pair.Key,pair.Value); }
        AdvanceTableRevision(); ResetCellRange(); _part?.Refresh(); InvalidateMeasure(); RaisePropertyChanged(nameof(MergedCells)); MergedCellsChanged?.Invoke(this, EventArgs.Empty);
    }
    public DrawingDataGridMerge? GetMerge(int row, int column)
    {
        if (!_mergeRows.TryGetValue(row, out var entries)) return null;
        var lo = 0; var hi = entries.Count;
        while (lo < hi) { var mid = lo + (hi - lo) / 2; if (entries[mid].Column <= column) lo = mid + 1; else hi = mid; }
        return lo > 0 && entries[lo - 1].LastColumn >= column ? entries[lo - 1] : null;
    }
    /// <summary>Data row coordinates exclude group headers/details; collapsed rows contribute no band.</summary>
    public IReadOnlyList<DrawingDataGridMergeFragment> GetMergeFragments(DrawingDataGridMerge merge)
    {
        if (merge is null) throw new ArgumentNullException(nameof(merge));
        if (!_mergedCells.Contains(merge)) throw new ArgumentException("The merge is not in this grid.", nameof(merge));
        if (RowLayout is not { } layout)
            return new[] { new DrawingDataGridMergeFragment(merge.Row, merge.LastRow, merge.Row * RowHeight, merge.RowSpan * RowHeight) };
        var result = new List<DrawingDataGridMergeFragment>();
        var first = -1; var last = -1; double top = 0, bottom = 0;
        for (var row = merge.Row; row <= merge.LastRow; row++)
        {
            var position = layout.RowTop(row); var height = layout.RowCellHeight(row);
            if (position < 0 || height <= 0) continue;
            if (first >= 0 && (row != last + 1 || Math.Abs(position - bottom) > .000001)) Flush();
            if (first < 0) { first = row; top = position; }
            last = row; bottom = position + height;
        }
        Flush(); return result.AsReadOnly();
        void Flush()
        {
            if (first < 0) return;
            result.Add(new(first, last, top, bottom - top)); first = -1;
        }
    }
    internal bool IsRowLoaded(int row) => row >= 0 && row < Rows.Count && (_pagedItems?.IsLoaded(row) ?? true);
    private void RetireMerges()
    {
        if (_mergedCells.Count == 0) return;
        CancelEdit(); _mergedCells = Array.Empty<DrawingDataGridMerge>(); _mergeRows.Clear();
        RaisePropertyChanged(nameof(MergedCells)); MergedCellsChanged?.Invoke(this, EventArgs.Empty);
    }
    internal DrawingDataGridCellRange ExpandMergedRange(DrawingDataGridCellRange range)
    {
        bool changed;
        do
        {
            changed = false;
            foreach (var merge in _mergedCells)
                if (merge.Row <= range.LastRow && merge.LastRow >= range.FirstRow && merge.Column <= range.LastColumn && merge.LastColumn >= range.FirstColumn &&
                    (merge.Row < range.FirstRow || merge.LastRow > range.LastRow || merge.Column < range.FirstColumn || merge.LastColumn > range.LastColumn))
                { range = new(Math.Min(range.FirstRow,merge.Row),Math.Min(range.FirstColumn,merge.Column),Math.Max(range.LastRow,merge.LastRow),Math.Max(range.LastColumn,merge.LastColumn)); changed = true; }
        } while (changed);
        return range;
    }
}
