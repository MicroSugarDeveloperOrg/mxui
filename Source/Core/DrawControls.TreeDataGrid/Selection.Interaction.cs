using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;
/// <summary>Input policy for a selection model. Geometry and virtualization remain owned by the control.</summary>
public interface IDrawingTreeDataGridSelectionInteraction
{
    bool IsCellSelected(int columnIndex, int rowIndex);
    bool IsRowSelected(IDrawingTreeDataGridRowModel row);
    bool IsRowSelected(int rowIndex);
    void OnKeyDown(DrawingTreeDataGrid grid, KeyEventArgs args);
    void OnPreviewKeyDown(DrawingTreeDataGrid grid, KeyEventArgs args);
    void OnKeyUp(DrawingTreeDataGrid grid, KeyEventArgs args);
    void OnTextInput(DrawingTreeDataGrid grid, TextInputEventArgs args);
    void OnPointerPressed(DrawingTreeDataGrid grid, DrawingRoutedPointerEventArgs args);
    void OnPointerMoved(DrawingTreeDataGrid grid, DrawingRoutedPointerEventArgs args);
    void OnPointerReleased(DrawingTreeDataGrid grid, DrawingRoutedPointerEventArgs args);
    event EventHandler? SelectionChanged;
}

public abstract partial class DrawingTreeDataGridSelectionModel : IDrawingTreeDataGridSelectionInteraction
{
    private event EventHandler? InteractionChanged;
    event EventHandler? IDrawingTreeDataGridSelectionInteraction.SelectionChanged { add => InteractionChanged += value; remove => InteractionChanged -= value; }

    public bool IsCellSelected(int columnIndex, int rowIndex) => rowIndex >= 0 && rowIndex < Owner.Rows.Count && CellSelected(columnIndex, Owner.RowIndexToModelIndex(rowIndex));
    public bool IsRowSelected(IDrawingTreeDataGridRowModel row) => row is not null && RowSelected(row.ModelIndexPath);
    public bool IsRowSelected(int rowIndex) => rowIndex >= 0 && rowIndex < Owner.Rows.Count && RowSelected(Owner.RowIndexToModelIndex(rowIndex));
    public virtual void OnPreviewKeyDown(DrawingTreeDataGrid grid, KeyEventArgs args)
    {
    }

    public virtual void OnKeyDown(DrawingTreeDataGrid grid, KeyEventArgs args)
    {
        if (!args.Handled)
            args.Handled = grid.HandleGridKey(args);
    }

    public virtual void OnKeyUp(DrawingTreeDataGrid grid, KeyEventArgs args)
    {
    }

    public virtual void OnTextInput(DrawingTreeDataGrid grid, TextInputEventArgs args) => grid.HandleGridText(args);
    public virtual void OnPointerPressed(DrawingTreeDataGrid grid, DrawingRoutedPointerEventArgs args)
    {
        if (args.GetPosition(grid)is not { } point)
            return;
        foreach (var row in grid.RowsPresenter?.GetRealizedElements().OfType<DrawingTreeDataGridRow>() ?? Enumerable.Empty<DrawingTreeDataGridRow>())
        {
            if (row.RowModel is not { } model || DrawingVisualGeometry.GetBounds(grid, row)is not { } bounds || !bounds.Contains(point.X, point.Y))
                continue;
            var local = point.X - bounds.X;
            var viewport = grid.RowsPresenter!.Viewport;
            foreach (var column in grid.ColumnLayout.Visible(viewport, grid.EffectiveFrozenColumnCount).Reverse())
            {
                var x = grid.ColumnLayout.X(column, viewport, grid.EffectiveFrozenColumnCount);
                var width = grid.ColumnLayout.Widths[column];
                if (grid.FlowDirection == DrawingFlowDirection.RightToLeft)
                    x = bounds.Width - x - width;
                if (column >= grid.EffectiveFrozenColumnCount && (grid.FlowDirection == DrawingFlowDirection.RightToLeft ? local > bounds.Width - grid.ColumnLayout.FrozenWidth : local < grid.ColumnLayout.FrozenWidth))
                    continue;
                if (local >= x && local < x + width)
                {
                    grid.RequestPosition(column, model.ModelIndexPath, args.Pointer.Modifiers, DrawingSelectionRequestedEventArgs.FromModifiers(args.Pointer.Modifiers));
                    return;
                }
            }
        }
    }

    public virtual void OnPointerMoved(DrawingTreeDataGrid grid, DrawingRoutedPointerEventArgs args)
    {
    }

    public virtual void OnPointerReleased(DrawingTreeDataGrid grid, DrawingRoutedPointerEventArgs args)
    {
    }
}
