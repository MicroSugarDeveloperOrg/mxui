namespace MicroSugar.Mxui.DrawControls;

/// <summary>Server-provided contiguous data-row ranges, never inferred from unloaded placeholders.</summary>
public sealed class DrawingDataGridPageGroup
{
    public object? Key { get; }
    public string? Header { get; }
    public int StartRowIndex { get; }
    public int RowCount { get; }
    public IReadOnlyList<DrawingDataGridPageGroup> Children { get; }
    public DrawingDataGridPageGroup(object? key, int startRowIndex, int rowCount, string? header = null,
        IEnumerable<DrawingDataGridPageGroup>? children = null)
    {
        if (startRowIndex < 0 || rowCount <= 0 || (long)startRowIndex + rowCount > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(rowCount));
        Key = key; Header = header; StartRowIndex = startRowIndex; RowCount = rowCount;
        var copy = children?.Take(4097).ToArray() ?? Array.Empty<DrawingDataGridPageGroup>();
        if (copy.Length > 4096 || copy.Any(child => child is null)) throw new ArgumentException("Invalid page group children.", nameof(children));
        Children = Array.AsReadOnly(copy);
    }
}

/// <summary>Immutable grouping for one source/query/count. Borrowed source; does not fetch or reorder data.</summary>
public sealed class DrawingDataGridPageGrouping
{
    public IAsyncIndexedItems Source { get; }
    public long? QueryVersion { get; }
    public int TotalCount { get; }
    public IReadOnlyList<DrawingDataGridPageGroup> Groups { get; }
    public DrawingDataGridPageGrouping(IAsyncIndexedItems source, IEnumerable<DrawingDataGridPageGroup> groups)
    {
        Source = source ?? throw new ArgumentNullException(nameof(source));
        TotalCount = source.Count; QueryVersion = (source as IAsyncIndexedRanges)?.QueryVersion;
        var copy = (groups ?? throw new ArgumentNullException(nameof(groups))).Take(4097).ToArray();
        var nodes = 0;
        Validate(copy, 0, TotalCount, 0);
        Groups = Array.AsReadOnly(copy);
        void Validate(IReadOnlyList<DrawingDataGridPageGroup> siblings, int start, int count, int depth)
        {
            if (depth > 16 || (nodes += siblings.Count) > 4096) throw new ArgumentException("Page grouping exceeds its depth/node budget.", nameof(groups));
            var position = start; var keys = new HashSet<object>(); var nullKey = new object();
            foreach (var group in siblings)
            {
                if (group is null || group.StartRowIndex != position || group.RowCount > (long)start + count - position || !keys.Add(group.Key ?? nullKey))
                    throw new ArgumentException("Page groups must uniquely and contiguously cover their parent range.", nameof(groups));
                if (group.Children.Count > 0) Validate(group.Children, group.StartRowIndex, group.RowCount, depth + 1);
                position += group.RowCount;
            }
            if (position != (long)start + count) throw new ArgumentException("Page groups must cover all rows in the current query.", nameof(groups));
        }
    }
}
