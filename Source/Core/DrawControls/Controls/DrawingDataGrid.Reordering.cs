using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDataGrid
{
    public static readonly BindableProperty<DrawingDataGrid, bool> CanUserReorderColumnsProperty =
        BindableProperty<DrawingDataGrid, bool>.Create(nameof(CanUserReorderColumns), true,
            propertyChanged: static (grid, _, value) => { if (!value) grid._part?.CancelColumnDrop(); });
    public bool CanUserReorderColumns { get => GetValue(CanUserReorderColumnsProperty); set => SetValue(CanUserReorderColumnsProperty, value); }
    public event EventHandler<DrawingDataGridColumnReorderingEventArgs>? ColumnReordering;
    public event EventHandler<DrawingDataGridColumnReorderingEventArgs>? ColumnReordered;
    public bool ReorderColumn(int oldIndex, int newIndex)
    {
        if (oldIndex < 0 || oldIndex >= Columns.Count || newIndex < 0 || newIndex >= Columns.Count) throw new ArgumentOutOfRangeException(nameof(oldIndex));
        if (IsDisposed || !IsInputEnabled || !CanUserReorderColumns || oldIndex == newIndex || IsEditing && !CommitEdit()) return false;
        var column = Columns[oldIndex]; if (!column.CanUserReorder) return false;
        var current = CurrentColumnIndex < Columns.Count ? Columns[CurrentColumnIndex] : null;
        var args = new DrawingDataGridColumnReorderingEventArgs(column, oldIndex, newIndex); ColumnReordering?.Invoke(this, args);
        if (args.Cancel || IsDisposed || !IsInputEnabled || !CanUserReorderColumns || !column.CanUserReorder ||
            oldIndex >= Columns.Count || newIndex >= Columns.Count || !ReferenceEquals(Columns[oldIndex], column)) return false;
        Columns.Move(oldIndex, newIndex); if (current is not null && Columns.Contains(current)) CurrentColumnIndex = Columns.IndexOf(current);
        RaiseColumnDisplayIndexChanged(oldIndex, newIndex);
        ColumnReordered?.Invoke(this, args); return true;
    }
}
