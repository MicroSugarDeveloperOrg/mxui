using System.Collections;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A generated column is about to be added; replace <see cref="Column"/> or set Cancel to skip it.</summary>
public sealed class DataGridAutoGeneratingColumnEventArgs(string? propertyName, DrawingDataGridColumn column) : EventArgs
{
    public string? PropertyName { get; } = propertyName;
    public DrawingDataGridColumn Column { get; set; } = column;
    public bool Cancel { get; set; }
}

// Standard AutoGenerateColumns over build-time generated column factories (DrawingDataGridColumnsAttribute).
// The item type is found from the source's items; members are never read by reflection.
public partial class DrawingDataGrid
{
    public static readonly BindableProperty<DrawingDataGrid, bool> AutoGenerateColumnsProperty =
        BindableProperty<DrawingDataGrid, bool>.Create(nameof(AutoGenerateColumns), false, propertyChanged: static (grid, _, _) => grid.RegenerateColumns());
    /// <summary>Add generated columns for the item type after the declared ones (default false).</summary>
    public bool AutoGenerateColumns { get => GetValue(AutoGenerateColumnsProperty); set => SetValue(AutoGenerateColumnsProperty, value); }
    public event EventHandler<DataGridAutoGeneratingColumnEventArgs>? AutoGeneratingColumn;
    private readonly List<DrawingDataGridColumn> _generatedColumns = new();
    private Type? _generatedFor;

    private void RegenerateColumns()
    {
        if (IsDisposed) return;
        var itemType = AutoGenerateColumns ? ItemType(ItemsSource) : null;
        if (itemType == _generatedFor && (itemType is null || _generatedColumns.Count > 0)) return;
        foreach (var column in _generatedColumns) Columns.Remove(column);
        _generatedColumns.Clear(); _generatedFor = itemType;
        if (itemType is null || !DrawingDataGridColumnRegistry.TryCreate(itemType, out var columns)) return;
        foreach (var generated in columns)
        {
            var args = new DataGridAutoGeneratingColumnEventArgs(generated.Binding?.PropertyName, generated);
            AutoGeneratingColumn?.Invoke(this, args);
            if (args.Cancel || args.Column is null || Columns.Contains(args.Column)) continue;
            _generatedColumns.Add(args.Column); Columns.Add(args.Column);
        }
    }
    private static Type? ItemType(IEnumerable? source)
    {
        if (source is null) return null;
        foreach (var item in source) if (item is not null) return item.GetType();
        // An empty source still names its element type through IEnumerable<T>; the registry checks it per registered type.
        return DrawingDataGridColumnRegistry.FindItemType(source);
    }
}
