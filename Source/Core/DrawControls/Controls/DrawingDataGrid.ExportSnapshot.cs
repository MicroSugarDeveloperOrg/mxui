using System.Globalization;
using System.IO;

namespace MicroSugar.Mxui.DrawControls;

public sealed class DrawingDataGridExportColumn
{
    public string Header { get; }
    public IReadOnlyList<string> HeaderGroups { get; }
    public double Width { get; }
    internal DrawingDataGridExportColumn(DrawingDataGridColumn column, double width)
    { Header = column.Header ?? ""; HeaderGroups = Array.AsReadOnly(column.HeaderGroups.ToArray()); Width = width; }
}

/// <summary>Bounded, formatted data independent of the live control, viewport and render backend.</summary>
public sealed class DrawingDataGridExportSnapshot
{
    public IReadOnlyList<DrawingDataGridExportColumn> Columns { get; }
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; }
    public IReadOnlyList<DrawingDataGridMerge> MergedCells { get; }
    public int FrozenColumnCount { get; }
    internal DrawingDataGridExportSnapshot(DrawingDataGridExportColumn[] columns, List<IReadOnlyList<string>> rows, DrawingDataGridMerge[] merges, int frozen)
    { Columns = Array.AsReadOnly(columns); Rows = rows.AsReadOnly(); MergedCells = Array.AsReadOnly(merges); FrozenColumnCount = frozen; }
}

public partial class DrawingDataGrid
{
    private CancellationTokenSource? _exportCancellation;
    private void CancelExports()
    { var previous = _exportCancellation; _exportCancellation = null; if (previous is null) return; try { previous.Cancel(); } finally { previous.Dispose(); } }
    private sealed class ExportPlan
    {
        internal DrawingDataGridExportColumn[] Columns = Array.Empty<DrawingDataGridExportColumn>();
        internal Func<object?, string>[] Format = Array.Empty<Func<object?, string>>();
        internal int[] Indexes = Array.Empty<int>();
        internal DrawingDataGridMerge[] Merges = Array.Empty<DrawingDataGridMerge>();
        internal Dictionary<int, DrawingDataGridMerge[]> MergeRows = new();
        internal DrawingDataGridCellSelection? Selection;
        internal HashSet<int>? SelectedRows;
        internal DrawingDataGridCellRange? Bounds;
        internal int Frozen;
        internal string Cell(int row, int column, object? item)
        {
            var index = Indexes[column];
            if (Selection is not null && !Selection.Contains(row, index)) return "";
            if (MergeRows.TryGetValue(row, out var regions))
            {
                var low = 0; var high = regions.Length;
                while (low < high) { var mid = low + (high - low) / 2; if (regions[mid].Column <= index) low = mid + 1; else high = mid; }
                if (low > 0 && regions[low - 1] is { } merge && merge.LastColumn >= index && (merge.Row != row || merge.Column != index)) return "";
            }
            return Format[column](item) ?? throw new InvalidOperationException("Export formatter returned null.");
        }
    }
    private ExportPlan CreateExportPlan(bool selectedOnly, bool formatted, Func<DrawingDataGridColumn, object?, string>? format, Func<DrawingDataGridColumn, double>? columnWidth, bool requireFormat)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingDataGrid));
        ApplyGridDeclarations();
        var plan = new ExportPlan { Merges = MergedCells.ToArray(), Frozen = FrozenColumnCount };
        plan.MergeRows = _mergeRows.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
        if (selectedOnly)
        {
            if (SelectionUnit == DrawingDataGridSelectionUnit.Cell) { plan.Selection = _cellSelection; plan.Bounds = CellSelectionBounds; }
            else plan.SelectedRows = new(SelectedIndexes);
        }
        var columns = Columns.Select((column, index) => (column, index)).Where(pair => pair.column.IsVisible &&
            (!selectedOnly || plan.Selection is null || plan.Bounds is { } bounds && pair.index >= bounds.FirstColumn && pair.index <= bounds.LastColumn)).ToArray();
        var culture = CultureInfo.ReadOnly((CultureInfo)CultureInfo.CurrentCulture.Clone());
        plan.Indexes = columns.Select(pair => pair.index).ToArray();
        plan.Columns = columns.Select(pair => new DrawingDataGridExportColumn(pair.column, columnWidth?.Invoke(pair.column) ??
            (pair.column.Width.IsAuto || pair.column.Width.IsStar ? Math.Max(32, pair.column.MinWidth) : Math.Max(13, Math.Max(pair.column.MinWidth, Math.Min(pair.column.MaxWidth, pair.column.Width.Value)))))).ToArray();
        plan.Format = columns.Select(pair =>
        {
            var column = pair.column; var binding = column.Binding; var stringFormat = formatted ? column.StringFormat : null;
            if (requireFormat && format is null && binding is null) throw new NotSupportedException("Template columns require an explicit export/print formatter.");
            return (Func<object?, string>)(item => format is not null ? format(column, item) : binding?.Format(binding.Read(item), stringFormat, culture) ?? "");
        }).ToArray();
        return plan;
    }
    private async Task ReadExportPagesAsync(Func<int, IReadOnlyList<object?>, CancellationToken, Task> consume, CancellationToken cancellationToken, bool requireSnapshotVersion)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource((_exportCancellation ??= new()).Token, cancellationToken);
        var token = cancellation.Token;
        token.ThrowIfCancellationRequested();
        Task task;
        if (_pagedItems is not null)
        {
            if (_pagedItems is not IAsyncIndexedExportSource source) throw new NotSupportedException("The paged source must implement IAsyncIndexedExportSource for complete export.");
            task = source.ExportAllAsync(consume, token, requireSnapshotVersion);
        }
        else
        {
            var rows = CompleteSnapshot();
            task = Task.Run(() => consume(0, rows, token), token);
        }
        await task.ConfigureAwait(false); token.ThrowIfCancellationRequested();
    }
    /// <summary>Streams the complete provider query without changing its viewport. Call on the UI thread.
    /// The caller owns the writer; cancellation/failure can leave a partial output. Formatters must be background-safe.</summary>
    public async Task ExportAsync(TextWriter writer, bool selectedOnly = false, bool includeHeaders = true, char delimiter = ',', bool formatted = true,
        CancellationToken cancellationToken = default, int maximumRows = 1000000, bool requireSnapshotVersion = false)
    {
        if (writer is null) throw new ArgumentNullException(nameof(writer));
        if (maximumRows < 1 || delimiter is '\r' or '\n' or '"') throw new ArgumentOutOfRangeException(nameof(maximumRows));
        cancellationToken.ThrowIfCancellationRequested();
        var plan = CreateExportPlan(selectedOnly, formatted, null, null, false); var written = 0; var headerWritten = false;
        await ReadExportPagesAsync(async (start, page, token) =>
        {
            if (includeHeaders && !headerWritten) { headerWritten = true; await writer.WriteLineAsync(string.Join(delimiter.ToString(), plan.Columns.Select(column => DelimitedText.Escape(column.Header, delimiter)))).ConfigureAwait(false); }
            for (var offset = 0; offset < page.Count; offset++)
            {
                token.ThrowIfCancellationRequested(); var row = checked(start + offset);
                if (selectedOnly && (plan.Selection is not null ? plan.Bounds is not { } bounds || row < bounds.FirstRow || row > bounds.LastRow : plan.SelectedRows?.Contains(row) != true)) continue;
                if (++written > maximumRows) throw new InvalidOperationException("Export row budget exceeded.");
                await writer.WriteLineAsync(string.Join(delimiter.ToString(), Enumerable.Range(0, plan.Columns.Length).Select(column => DelimitedText.Escape(plan.Cell(row, column, page[offset]), delimiter)))).ConfigureAwait(false);
            }
        }, cancellationToken, requireSnapshotVersion).ConfigureAwait(false);
        if (includeHeaders && !headerWritten) await writer.WriteLineAsync(string.Join(delimiter.ToString(), plan.Columns.Select(column => DelimitedText.Escape(column.Header, delimiter)))).ConfigureAwait(false);
    }
    /// <summary>Captures formatted rows for printing. Default budgets: 100k rows, 1M cells, 16M UTF-16 characters.</summary>
    public async Task<DrawingDataGridExportSnapshot> CaptureExportAsync(Func<DrawingDataGridColumn, object?, string>? format = null,
        Func<DrawingDataGridColumn, double>? columnWidth = null, int maximumRows = 100000, CancellationToken cancellationToken = default, bool requireSnapshotVersion = false)
    {
        if (maximumRows < 1) throw new ArgumentOutOfRangeException(nameof(maximumRows));
        cancellationToken.ThrowIfCancellationRequested();
        var plan = CreateExportPlan(false, true, format, columnWidth, true); var rows = new List<IReadOnlyList<string>>(); long characters = 0;
        await ReadExportPagesAsync((start, page, token) =>
        {
            if ((long)rows.Count + page.Count > maximumRows || ((long)rows.Count + page.Count) * plan.Columns.Length > 1000000) throw new InvalidOperationException("Print snapshot row/cell budget exceeded.");
            for (var offset = 0; offset < page.Count; offset++)
            {
                token.ThrowIfCancellationRequested(); var cells = new string[plan.Columns.Length];
                for (var column = 0; column < cells.Length; column++) { cells[column] = plan.Cell(start + offset, column, page[offset]); characters += cells[column].Length; }
                if (characters > 16000000) throw new InvalidOperationException("Print snapshot text budget exceeded.");
                rows.Add(Array.AsReadOnly(cells));
            }
            return Task.CompletedTask;
        }, cancellationToken, requireSnapshotVersion).ConfigureAwait(false);
        return FinishExportSnapshot(plan, rows);
    }
    public DrawingDataGridExportSnapshot CaptureExportSnapshot(Func<DrawingDataGridColumn, object?, string>? format = null, Func<DrawingDataGridColumn, double>? columnWidth = null)
    {
        var plan = CreateExportPlan(false, true, format, columnWidth, true); var items = CompleteSnapshot();
        if ((long)items.Count * plan.Columns.Length > 1000000) throw new InvalidOperationException("Print snapshot cell budget exceeded.");
        long characters = 0; var rows = new List<IReadOnlyList<string>>(items.Count);
        for (var row = 0; row < items.Count; row++)
        {
            var cells = Enumerable.Range(0, plan.Columns.Length).Select(column => plan.Cell(row, column, items[row])).ToArray();
            characters += cells.Sum(cell => (long)cell.Length); if (characters > 16000000) throw new InvalidOperationException("Print snapshot text budget exceeded.");
            rows.Add(Array.AsReadOnly(cells));
        }
        return FinishExportSnapshot(plan, rows);
    }
    private static DrawingDataGridExportSnapshot FinishExportSnapshot(ExportPlan plan, List<IReadOnlyList<string>> rows)
    {
        var merges = plan.Merges.Select(merge =>
        {
            var first = Array.IndexOf(plan.Indexes, merge.Column); var last = Array.IndexOf(plan.Indexes, merge.LastColumn);
            if (merge.LastRow >= rows.Count || first < 0 || last - first + 1 != merge.ColumnSpan) throw new InvalidOperationException("Exported merge crosses missing rows or hidden columns.");
            return new DrawingDataGridMerge(merge.Row, first, merge.RowSpan, merge.ColumnSpan);
        }).ToArray();
        return new(plan.Columns, rows, merges, plan.Frozen);
    }
}
