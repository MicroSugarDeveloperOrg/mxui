namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingDataGrid
{
    /// <summary>UI-thread copy in current sort/filter order, independent of realized rows. Remote providers require an explicit asynchronous export query.</summary>
    public IReadOnlyList<object?> GetViewItemsSnapshot(int maximumRows=100000)
    {
        if(IsDisposed)throw new ObjectDisposedException(nameof(DrawingDataGrid));if(maximumRows<1)throw new ArgumentOutOfRangeException(nameof(maximumRows));
        if(_pagedItems is not null)throw new NotSupportedException("Paged DataGrid export requires a complete provider query; placeholders are never printed as data.");
        var rows = new object?[Math.Min(maximumRows, Rows.Count)];
        for (int i = 0; i < rows.Length; i++) rows[i] = Rows[i];
        return Array.AsReadOnly(rows);
    }

    internal IReadOnlyList<object?> CompleteSnapshot()
    {
        if (!IsDisposed && _pagedItems is null && Rows.Count > 100000)throw new InvalidOperationException("DataGrid export exceeds the configured row budget.");
        return GetViewItemsSnapshot();
    }
}
