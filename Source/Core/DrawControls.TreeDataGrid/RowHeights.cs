using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;
public abstract partial class DrawingTreeDataGridSource
{
    private readonly Dictionary<DrawingTreeDataGridIndexPath, GridLength> _rowHeights = new();
    internal IEnumerable<KeyValuePair<DrawingTreeDataGridIndexPath, GridLength>> HeightOverrides => _rowHeights;

    private GridLength GetRowHeight(DrawingTreeDataGridIndexPath path) => _rowHeights.TryGetValue(path, out var height) ? height : GridLength.Auto;
    internal TreeGridRowModel CreateRowModel(object? model, DrawingTreeDataGridIndexPath path, int depth, bool hasChildren, bool expanded, int position = 0, int size = 0)
        => new(model, path, depth, hasChildren, expanded, position, size, GetRowHeight(path), _weakSelf);

    internal void SetRowHeight(object? model, DrawingTreeDataGridIndexPath path, GridLength height)
    {
        if (IsDisposed || !TryModel(path, out var current) || !DrawingTreeDataGridSelectionModel.SameModel(current, model) || GetRowHeight(path) == height)
            return;
        if (height.IsAuto)
            _rowHeights.Remove(path);
        else
            _rowHeights[path] = height;
        _revision++;
        _rows.PublishReset();
        _viewChanged?.Invoke(this, EventArgs.Empty);
    }
}
