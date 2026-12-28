using MicroSugar.Mxui.Data;
using System.Globalization;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDataGrid
{
    public static readonly BindableProperty<DrawingDataGrid, bool> CanUserFilterColumnsProperty = BindableProperty<DrawingDataGrid, bool>.Create(nameof(CanUserFilterColumns), false,
        propertyChanged: static (grid, _, _) => grid._part?.Refresh());
    public bool CanUserFilterColumns { get => GetValue(CanUserFilterColumnsProperty); set => SetValue(CanUserFilterColumnsProperty, value); }
    public IReadOnlyList<DrawingDataGridColumnFilter> ColumnFilters { get; private set; } = Array.Empty<DrawingDataGridColumnFilter>();
    private EventHandler<DrawingDataGridFilterRequestedEventArgs>? _filterRequested;
    public event EventHandler<DrawingDataGridFilterRequestedEventArgs>? ColumnFilterRequested
    {
        add { _filterRequested += value; if (_pagedItems is not null) _part?.Refresh(); }
        remove { _filterRequested -= value; if (_pagedItems is not null) _part?.Refresh(); }
    }
    public void SetColumnFilters(IEnumerable<DrawingDataGridColumnFilter> filters)
    {
        if (filters is null) throw new ArgumentNullException(nameof(filters));
        var copy = filters.ToArray();
        if (copy.Any(rule => rule is null || !Columns.Contains(rule.Column) || !ReferenceEquals(rule.Accessor, rule.Column.Binding)) || copy.Select(rule => rule.Column).Distinct().Count() != copy.Length)
            throw new ArgumentException("Each filter requires a distinct current column and its current value accessor.", nameof(filters));
        ConfigureViewCore(Filter, GroupDescriptions.ToArray(), copy);
    }
    public void SetColumnFilter(DrawingDataGridColumn column, DrawingDataGridColumnFilter? filter)
    {
        if (column is null) throw new ArgumentNullException(nameof(column));
        if (!Columns.Contains(column) || filter is not null && !ReferenceEquals(filter.Column, column)) throw new ArgumentException("The filter must belong to this column in this grid.", nameof(column));
        SetColumnFilters(ColumnFilters.Where(rule => !ReferenceEquals(rule.Column, column)).Concat(filter is null ? Array.Empty<DrawingDataGridColumnFilter>() : new[] { filter }));
    }
    public void ClearColumnFilters() => SetColumnFilters(Array.Empty<DrawingDataGridColumnFilter>());
    public bool RequestColumnFilter(DrawingDataGridColumn column)
    {
        if (IsDisposed || !IsInputEnabled || !CanUserFilterColumns || !Columns.Contains(column) || !column.CanUserFilter || column.Binding is null || !CanRequestFilter) return false;
        CloseDistinctEditor();
        var args = new DrawingDataGridFilterRequestedEventArgs(column);
        _filterRequested?.Invoke(this, args);
        return args.Handled;
    }
    private static Predicate<object?>? ComposeFilter(Predicate<object?>? rowFilter, IReadOnlyList<DrawingDataGridColumnFilter> columns)
    {
        if (columns.Count == 0) return rowFilter;
        var rules = columns.ToArray(); var culture = CultureInfo.ReadOnly((CultureInfo)CultureInfo.CurrentCulture.Clone());
        return row => { if (rowFilter is not null && !rowFilter(row)) return false; foreach (var rule in rules) if (!rule.Matches(row, culture)) return false; return true; };
    }
    private void PruneColumnFilters()
    {
        var valid = ColumnFilters.Where(rule => Columns.Contains(rule.Column) && ReferenceEquals(rule.Column.Binding, rule.Accessor)).ToArray();
        if (valid.Length != ColumnFilters.Count) SetColumnFilters(valid);
    }
}
