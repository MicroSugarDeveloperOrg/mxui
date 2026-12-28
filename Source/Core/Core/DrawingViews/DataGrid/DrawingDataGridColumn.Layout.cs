using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard TableViewColumn members on Mxui's grid column: the laid-out width, the effective resize permission, a
// per-column header theme and the owning grid. All but HeaderTheme are derived state the grid publishes.
public abstract partial class DrawingDataGridColumn
{
    private static readonly BindablePropertyKey<DrawingDataGridColumn, double> ActualWidthKey =
        BindableProperty<DrawingDataGridColumn, double>.CreateReadOnly(nameof(ActualWidth), 0d);
    /// <summary>The width the grid lays this column out at; 0 while it is hidden or not laid out.</summary>
    public static readonly BindableProperty<DrawingDataGridColumn, double> ActualWidthProperty = ActualWidthKey.BindableProperty;
    public double ActualWidth => GetValue(ActualWidthProperty);
    internal void SetActualWidth(double width) { if (ActualWidth != width) SetValue(ActualWidthKey, width); }

    /// <summary>Theme for this column's header; overrides the grid's <c>ColumnHeaderTheme</c>, like <see cref="CellTheme"/>.</summary>
    public static readonly BindableProperty<DrawingDataGridColumn, IDrawingControlTheme?> HeaderThemeProperty =
        BindableProperty<DrawingDataGridColumn, IDrawingControlTheme?>.Create(nameof(HeaderTheme), null);
    public IDrawingControlTheme? HeaderTheme { get => GetValue(HeaderThemeProperty); set => SetValue(HeaderThemeProperty, value); }

    /// <summary>The grid this column belongs to (standard TableViewColumn.TableView); null outside a grid.</summary>
    public IDrawingDataGrid? DataGrid => Owner?.Grid;
    /// <summary>Whether the user can resize this column: its own <see cref="CanUserResize"/> and the grid's
    /// CanUserResizeColumns. False outside a grid.</summary>
    public bool CanUserEffectivelyResize => CanUserResize && DataGrid?.CanUserResizeColumns == true;

    /// <summary>The names of derived state the grid publishes; changes to them never require a new layout.</summary>
    internal static bool IsDerivedState(string? propertyName)
        => propertyName is nameof(DisplayIndex) or nameof(ActualWidth) or nameof(CanUserEffectivelyResize) or nameof(DataGrid);
    internal void NotifyOwnerChanged() { RaisePropertyChanged(nameof(DataGrid)); RaisePropertyChanged(nameof(CanUserEffectivelyResize)); }

    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == CanUserResizeProperty) RaisePropertyChanged(nameof(CanUserEffectivelyResize));
    }
}
