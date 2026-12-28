namespace MicroSugar.Mxui.DrawControls;

/// <summary>Standard XAML DataGrid pseudo-classes: :empty-columns, :empty-rows and :invalid (the cell being edited
/// has a validation error, matching the standard DataGrid.IsValid).</summary>
[DrawingPseudoClasses("empty-columns", "empty-rows", "invalid")]
public partial class DrawingDataGrid
{
    private bool _publishedEmptyColumns = true;

    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (Columns.Count == 0) yield return "empty-columns";
        if (Rows.Count == 0) yield return "empty-rows";
        if (_editingCell is DrawingDataGridCell { HasError: true }) yield return "invalid";
    }

    /// <summary>:empty-columns may be true before styles observe the grid, so its change re-matches live states.</summary>
    private void PublishColumnCountState()
    {
        var empty = Columns.Count == 0;
        if (empty == _publishedEmptyColumns) return;
        _publishedEmptyColumns = empty;
        NotifyStyleChanged();
    }

    internal void EditingCellStateChanged() { if (!IsDisposed) NotifyStyleChanged(); }
}
