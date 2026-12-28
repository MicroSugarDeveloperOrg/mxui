using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession
{
    private IDrawingNativeChildLayoutScope? TryBeginPageGrid(DrawingGrid grid)
    {
        if (ContentIdentities is not { } identities || grid.LayoutRect is not { Width: > 0, Height: > 0 }) return null;
        var interactiveTemplate = IsInteractiveTemplatePanel(grid);
        if (!interactiveTemplate && !IsPagePanel(grid)) return null;

        var columns = grid.GetArrangedTracks(Orientation.Horizontal);
        var rows = grid.GetArrangedTracks(Orientation.Vertical);
        if (columns.Count == 0 || rows.Count == 0) return null;
        var rightToLeft = DrawingFlowLayout.IsRightToLeft(grid);
        var indices = new Dictionary<IDrawingElement, int>(ReferenceEqualityComparer.Instance);
        var cells = new List<double>(grid.Children.Count * 9);
        int? zIndex = null;
        foreach (var child in grid.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, grid)) continue;
            var layer = child is IDrawingVisualState state ? state.ZIndex : 0;
            if (zIndex is { } expected && layer != expected) return null;
            zIndex = layer;
            var element = child as DrawingElement;
            var column = element is null ? 0 : DrawingGrid.GetColumn(element);
            var row = element is null ? 0 : DrawingGrid.GetRow(element);
            var columnSpan = element is null ? 1 : DrawingGrid.GetColumnSpan(element);
            var rowSpan = element is null ? 1 : DrawingGrid.GetRowSpan(element);
            if (column + columnSpan > columns.Count || row + rowSpan > rows.Count) return null;
            var layout = child.LayoutRect;
            var x = layout.X - columns[rightToLeft ? column + columnSpan - 1 : column].X;
            var y = layout.Y - rows[row].Y;
            if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(layout.Width) || !double.IsFinite(layout.Height)) return null;

            indices.Add(child, indices.Count);
            cells.Add(identities.GetId(child));
            cells.Add(column + 1);
            cells.Add(row + 1);
            cells.Add(columnSpan);
            cells.Add(rowSpan);
            cells.Add(x);
            cells.Add(y);
            cells.Add(layout.Width);
            cells.Add(layout.Height);
        }
        if (indices.Count == 0) return null;
        var columnSizes = GridTracks(grid, columns, horizontal: true, rows[0].Width, grid.ColumnSpacing);
        var rowSizes = GridTracks(grid, rows, horizontal: false, columns[0].Height, grid.RowSpacing);
        var cellData = cells.ToArray();
        return new PageLayoutScope(this, indices, () => DomInterop.BeginPageGrid(ImmediateSession,
            rows[0].Width, columns[0].Height, grid.ColumnSpacing, grid.RowSpacing, rightToLeft, columnSizes, rowSizes, cellData, interactiveTemplate));
    }

    private static double[] GridTracks(DrawingGrid grid, IReadOnlyList<Rect> arranged, bool horizontal, double available, double gap)
    {
        var settled = new double[arranged.Count];
        var weights = new double[arranged.Count];
        var fixedSize = gap * (arranged.Count - 1);
        var totalWeight = 0d;
        for (var index = 0; index < arranged.Count; index++)
        {
            var column = horizontal && index < grid.ColumnDefinitions.Count ? grid.ColumnDefinitions[index] : null;
            var row = !horizontal && index < grid.RowDefinitions.Count ? grid.RowDefinitions[index] : null;
            var length = column?.Width ?? row?.Height ?? GridLength.Star(1);
            settled[index] = horizontal ? arranged[index].Width : arranged[index].Height;
            if (!length.IsStar || length.Value <= 0 || !double.IsFinite(length.Value) ||
                column is { MinWidth: > 0 } or { MaxWidth: > 0 } or { SharedSizeGroup: not null } ||
                row is { MinHeight: > 0 } or { MaxHeight: > 0 } or { SharedSizeGroup: not null })
            {
                fixedSize += settled[index];
                continue;
            }
            weights[index] = length.Value;
            totalWeight += length.Value;
        }

        if (totalWeight <= 0 || !double.IsFinite(totalWeight) || available <= fixedSize) return settled;
        var remaining = available - fixedSize;
        for (var index = 0; index < arranged.Count; index++)
            if (weights[index] > 0 && Math.Abs(remaining * (weights[index] / totalWeight) - settled[index]) > .01)
                return settled;

        // Negative entries carry CSS fraction weights. Keep the fractions' total
        // at least one so the browser distributes all remaining space.
        var divisor = Math.Min(1, totalWeight);
        for (var index = 0; index < arranged.Count; index++)
            if (weights[index] > 0) settled[index] = -weights[index] / divisor;
        return settled;
    }
}

internal static partial class DomInterop
{
    [JSImport("beginPageGrid", WasmDrawingInterop.Module)]
    internal static partial bool BeginPageGrid(JSObject session, double width, double height, double columnGap, double rowGap,
        bool rightToLeft, double[] columns, double[] rows, double[] cells, bool interactiveTemplate);
}
