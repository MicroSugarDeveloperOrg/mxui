using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>What keyboard copy (Ctrl+C) puts on the clipboard.</summary>
public enum DataGridClipboardCopyMode { None, ExcludeHeader, IncludeHeader }
/// <summary>When row details are shown.</summary>
public enum DataGridRowDetailsVisibilityMode
{
    /// <summary>Only rows expanded explicitly (SetRowDetailsExpanded / ExpandedRowDetailsSource): Mxui's default.</summary>
    Collapsed,
    /// <summary>Every row (each expanded row costs layout; prefer VisibleWhenSelected for large sources).</summary>
    Visible,
    /// <summary>The selected rows.</summary>
    VisibleWhenSelected,
}

// Standard DataGrid members: grid-wide column width defaults (a column's own value wins), CurrentColumn,
// ClipboardCopyMode and RowDetailsVisibilityMode on top of Mxui's explicit row details expansion.
public partial class DrawingDataGrid
{
    public static readonly BindableProperty<DrawingDataGrid, GridLength?> ColumnWidthProperty =
        BindableProperty<DrawingDataGrid, GridLength?>.Create(nameof(ColumnWidth), null, propertyChanged: static (grid, _, _) => grid.ApplyColumnDefaults());
    public static readonly BindableProperty<DrawingDataGrid, double?> MinColumnWidthProperty =
        BindableProperty<DrawingDataGrid, double?>.Create(nameof(MinColumnWidth), null, validateValue: static (_, v) => v is null or >= 0,
            propertyChanged: static (grid, _, _) => grid.ApplyColumnDefaults());
    [Data.XamlKeywords(Unlimited = Data.XamlKeywordValue.Null)]
    public static readonly BindableProperty<DrawingDataGrid, double?> MaxColumnWidthProperty =
        BindableProperty<DrawingDataGrid, double?>.Create(nameof(MaxColumnWidth), null, validateValue: static (_, v) => v is null or > 0,
            propertyChanged: static (grid, _, _) => grid.ApplyColumnDefaults());
    public static readonly BindableProperty<DrawingDataGrid, DataGridClipboardCopyMode> ClipboardCopyModeProperty =
        BindableProperty<DrawingDataGrid, DataGridClipboardCopyMode>.Create(nameof(ClipboardCopyMode), DataGridClipboardCopyMode.ExcludeHeader);
    public static readonly BindableProperty<DrawingDataGrid, DataGridRowDetailsVisibilityMode> RowDetailsVisibilityModeProperty =
        BindableProperty<DrawingDataGrid, DataGridRowDetailsVisibilityMode>.Create(nameof(RowDetailsVisibilityMode), DataGridRowDetailsVisibilityMode.Collapsed,
            propertyChanged: static (grid, _, _) => grid.ApplyRowDetailsMode());

    /// <summary>Default width for columns that do not set their own (null keeps the column default).</summary>
    public GridLength? ColumnWidth { get => GetValue(ColumnWidthProperty); set => SetValue(ColumnWidthProperty, value); }
    public double? MinColumnWidth { get => GetValue(MinColumnWidthProperty); set => SetValue(MinColumnWidthProperty, value); }
    public double? MaxColumnWidth { get => GetValue(MaxColumnWidthProperty); set => SetValue(MaxColumnWidthProperty, value); }
    public DataGridClipboardCopyMode ClipboardCopyMode { get => GetValue(ClipboardCopyModeProperty); set => SetValue(ClipboardCopyModeProperty, value); }
    public DataGridRowDetailsVisibilityMode RowDetailsVisibilityMode { get => GetValue(RowDetailsVisibilityModeProperty); set => SetValue(RowDetailsVisibilityModeProperty, value); }

    /// <summary>The column at <see cref="CurrentColumnIndex"/> (null when none).</summary>
    public DrawingDataGridColumn? CurrentColumn
    {
        get => CurrentColumnIndex >= 0 && CurrentColumnIndex < Columns.Count ? Columns[CurrentColumnIndex] : null;
        set => CurrentColumnIndex = value is null ? -1 : Columns.IndexOf(value);
    }

    private readonly object _columnDefaults = new();
    private void ApplyColumnDefaults()
    {
        foreach (var column in Columns)
        {
            if (ColumnWidth is { } width) column.SetValueFromProvider(DrawingDataGridColumn.WidthProperty, width, BindableValuePriority.ThemeTrigger, _columnDefaults);
            else column.ClearValueFromProvider(DrawingDataGridColumn.WidthProperty, _columnDefaults);
            if (MinColumnWidth is { } min) column.SetValueFromProvider(DrawingDataGridColumn.MinWidthProperty, min, BindableValuePriority.ThemeTrigger, _columnDefaults);
            else column.ClearValueFromProvider(DrawingDataGridColumn.MinWidthProperty, _columnDefaults);
            if (MaxColumnWidth is { } max) column.SetValueFromProvider(DrawingDataGridColumn.MaxWidthProperty, max, BindableValuePriority.ThemeTrigger, _columnDefaults);
            else column.ClearValueFromProvider(DrawingDataGridColumn.MaxWidthProperty, _columnDefaults);
        }
    }

    private bool _applyingDetailsMode;
    private void ApplyRowDetailsMode()
    {
        if (_applyingDetailsMode || IsDisposed || RowDetailsVisibilityMode == DataGridRowDetailsVisibilityMode.Collapsed) return;
        _applyingDetailsMode = true;
        try
        {
            var count = Rows.Count;
            var wanted = new HashSet<int>(RowDetailsVisibilityMode == DataGridRowDetailsVisibilityMode.Visible
                ? Enumerable.Range(0, count) : SelectedIndexes.Where(row => row >= 0 && row < count));
            foreach (var row in _expandedDetails.Where(row => !wanted.Contains(row)).ToArray()) SetRowDetailsExpanded(row, false);
            foreach (var row in wanted) SetRowDetailsExpanded(row, true);
        }
        finally { _applyingDetailsMode = false; }
    }

    private void InitializeStandardMembers()
    {
        SelectionChanged += (_, _) => { if (RowDetailsVisibilityMode == DataGridRowDetailsVisibilityMode.VisibleWhenSelected) ApplyRowDetailsMode(); CheckCurrentCell(); };
    }
}
