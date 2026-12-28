using System.ComponentModel;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;
public sealed class DrawingTreeDataGridCellEventArgs(DrawingControl cell, int columnIndex, int rowIndex) : EventArgs
{
    public DrawingControl Cell { get; } = cell;
    public int ColumnIndex { get; } = columnIndex;
    public int RowIndex { get; } = rowIndex;
}

public sealed class DrawingTreeDataGridRowEventArgs(DrawingTreeDataGridRow row, int rowIndex) : EventArgs
{
    public DrawingTreeDataGridRow Row { get; } = row;
    public int RowIndex { get; } = rowIndex;
}

public sealed class DrawingTreeDataGridColumnReorderingEventArgs(DrawingTreeDataGridColumn column, int oldIndex, int newIndex) : CancelEventArgs
{
    public DrawingTreeDataGridColumn Column { get; } = column;
    public int OldIndex { get; } = oldIndex;
    public int NewIndex { get; } = newIndex;
}

public sealed class DrawingTreeDataGridColumnReorderedEventArgs(DrawingTreeDataGridColumn column, int oldIndex, int newIndex) : EventArgs
{
    public DrawingTreeDataGridColumn Column { get; } = column;
    public int OldIndex { get; } = oldIndex;
    public int NewIndex { get; } = newIndex;
}

public sealed class DrawingTreeDataGridRowDragStartedEventArgs : CancelEventArgs
{
    public DrawingTreeDataGridRowDragStartedEventArgs(IEnumerable<object?> models)
    {
        Models = Array.AsReadOnly(models?.ToArray() ?? throw new ArgumentNullException(nameof(models)));
    }

    internal DrawingTreeDataGridRowDragStartedEventArgs(IReadOnlyList<DrawingTreeDataGridIndexPath> indexes, IEnumerable<object?> models) : this(models)
    {
        ModelIndexes = Array.AsReadOnly(indexes.ToArray());
    }

    public IReadOnlyList<DrawingTreeDataGridIndexPath> ModelIndexes { get; } = Array.Empty<DrawingTreeDataGridIndexPath>();
    public IEnumerable<object?> Models { get; }
    public DragEffect AllowedEffects { get; set; } = DragEffect.Move;
    public object? Data { get; set; }
}

public sealed class DrawingTreeDataGridRowDragEventArgs : CancelEventArgs
{
    public DrawingTreeDataGridRowDragEventArgs(DrawingTreeDataGridRow targetRow, DragEventArgs inner)
    {
        TargetRow = targetRow ?? throw new ArgumentNullException(nameof(targetRow));
        Inner = inner ?? throw new ArgumentNullException(nameof(inner));
        TargetIndex = targetRow.RowModel?.ModelIndexPath ?? default;
    }

    internal DrawingTreeDataGridRowDragEventArgs(IReadOnlyList<DrawingTreeDataGridIndexPath> indexes, DrawingTreeDataGridRow targetRow, DragEventArgs inner, DrawingTreeDataGridRowDropPosition position) : this(targetRow, inner)
    {
        ModelIndexes = Array.AsReadOnly(indexes.ToArray());
        Position = position;
    }

    public IReadOnlyList<DrawingTreeDataGridIndexPath> ModelIndexes { get; } = Array.Empty<DrawingTreeDataGridIndexPath>();
    public DrawingTreeDataGridIndexPath TargetIndex { get; }
    public DrawingTreeDataGridRow TargetRow { get; }
    public DragEventArgs Inner { get; }
    public DrawingTreeDataGridRowDropPosition Position { get; set; }
    public object? Data { get; set; }
    public bool Handled { get; set; }
}

public sealed class DrawingTreeDataGridChildIndexChangedEventArgs(IDrawingElement? child, int index) : EventArgs
{
    public IDrawingElement? Child { get; } = child;
    public int Index { get; } = index;
}
