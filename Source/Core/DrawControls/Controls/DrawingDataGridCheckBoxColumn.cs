using System.ComponentModel;
using System.Globalization;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Standard XAML DataGridCheckBoxColumn: each cell shows a check box for the column's bool (or bool?) value. Toggling
/// writes through the column Binding accessor unless the grid, the column or the binding is read-only. The cell
/// follows the item's property change notifications. IsThreeState allows the indeterminate (null) state.
/// </summary>
public sealed class DrawingDataGridCheckBoxColumn : DrawingDataGridColumn
{
    public static readonly BindableProperty<DrawingDataGridCheckBoxColumn, bool> IsThreeStateProperty =
        BindableProperty<DrawingDataGridCheckBoxColumn, bool>.Create(nameof(IsThreeState), false);
    /// <summary>Allow the indeterminate (null) state when the bound value is a bool?.</summary>
    public bool IsThreeState { get => GetValue(IsThreeStateProperty); set => SetValue(IsThreeStateProperty, value); }

    public DrawingDataGridCheckBoxColumn() => CellTemplate = new DrawingDataTemplate(CreateCell);

    private IDrawingElement CreateCell(object? item)
    {
        var box = new DrawingCheckBox { IsThreeState = IsThreeState, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var syncing = false;
        void Read() { syncing = true; try { box.IsChecked = Binding?.Read(item) is bool value ? value : null; } finally { syncing = false; } }
        Read();
        box.IsEnabled = !IsReadOnly && Binding is { CanWrite: true };
        box.IsCheckedChanged += (_, _) =>
        {
            if (syncing || Binding is not { CanWrite: true } binding) return;
            var grid = FindGrid(box);
            if (IsReadOnly || grid?.IsReadOnly == true || !binding.TryWrite(item, box.IsChecked?.ToString() ?? "", CultureInfo.InvariantCulture, out _)) Read();
        };
        if (item is INotifyPropertyChanged notify)
        {
            void Changed(object? sender, PropertyChangedEventArgs e)
            { if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == Binding?.PropertyName) Read(); }
            notify.PropertyChanged += Changed;
            box.Disposed += (_, _) => notify.PropertyChanged -= Changed;
        }
        return box;
    }

    private static DrawingDataGrid? FindGrid(IDrawingElement element)
    {
        for (var node = element.VisualParent; node is not null; node = node.VisualParent) if (node is DrawingDataGrid grid) return grid;
        return null;
    }
}
