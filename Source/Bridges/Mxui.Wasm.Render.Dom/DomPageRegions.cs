using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession
{
    private IDrawingNativeChildLayoutScope? TryBeginPageRegions(DrawingPanel panel)
    {
        if (ContentIdentities is not { } identities || !IsPagePanel(panel) ||
            panel.LayoutRect is not { Width: > 0, Height: > 0 } bounds) return null;

        var relative = panel is DrawingRelativePanel;
        var columns = new SortedSet<double> { 0, bounds.Width };
        var rows = new SortedSet<double> { 0, bounds.Height };
        var items = new List<(DrawingElement Child, Rect Slot)>();
        var indices = new Dictionary<IDrawingElement, int>(ReferenceEqualityComparer.Instance);
        int? layer = null;
        foreach (var child in panel.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, panel)) continue;
            if (child is not DrawingElement element || !element.TryGetArrangedSlot(out var logicalSlot) ||
                logicalSlot.IsEmpty || layer is { } z && element.ZIndex != z) return null;
            layer = element.ZIndex;

            var slot = DrawingFlowLayout.ConvertSlot(panel, logicalSlot);
            // Relative constraints can place a child outside the panel. An
            // in-bounds track map must not shift or clip such content.
            if (relative && (slot.Left < 0 || slot.Top < 0 || slot.Right > bounds.Width || slot.Bottom > bounds.Height))
                return null;
            columns.Add(slot.Left);
            columns.Add(slot.Right);
            rows.Add(slot.Top);
            rows.Add(slot.Bottom);
            indices.Add(child, items.Count);
            items.Add((element, slot));
        }
        if (items.Count == 0) return null;

        // Use physical slot boundaries for both docked regions and resolved
        // relative constraints. Shared layout still resolves the references.
        var x = columns.ToArray();
        var y = rows.ToArray();
        if (relative && (x.Length > 1001 || y.Length > 1001)) return null;
        var cells = new double[items.Count * 9];
        for (var index = 0; index < items.Count; index++)
        {
            var (child, slot) = items[index];
            var left = Array.BinarySearch(x, slot.Left);
            var top = Array.BinarySearch(y, slot.Top);
            var start = index * 9;
            cells[start] = identities.GetId(child);
            cells[start + 1] = left + 1;
            cells[start + 2] = top + 1;
            cells[start + 3] = Array.BinarySearch(x, slot.Right) - left;
            cells[start + 4] = Array.BinarySearch(y, slot.Bottom) - top;
            // The live child's resolved alignment, margins and dimensions remain
            // relative to its allocated region.
            cells[start + 5] = child.LayoutRect.X - slot.X;
            cells[start + 6] = child.LayoutRect.Y - slot.Y;
            cells[start + 7] = child.LayoutRect.Width;
            cells[start + 8] = child.LayoutRect.Height;
        }
        var columnSizes = TrackSizes(x);
        var rowSizes = TrackSizes(y);
        return new PageLayoutScope(this, indices,
            () => relative
                ? DomInterop.BeginPageRelative(ImmediateSession, bounds.Width, bounds.Height, columnSizes, rowSizes, cells)
                : DomInterop.BeginPageDock(ImmediateSession, bounds.Width, bounds.Height, columnSizes, rowSizes, cells));
    }

    private static double[] TrackSizes(double[] positions)
    {
        var sizes = new double[positions.Length - 1];
        for (var i = 0; i < sizes.Length; i++) sizes[i] = positions[i + 1] - positions[i];
        return sizes;
    }
}

internal static partial class DomInterop
{
    [JSImport("beginPageDock", WasmDrawingInterop.Module)]
    internal static partial bool BeginPageDock(JSObject session, double width, double height, double[] columns, double[] rows, double[] cells);

    [JSImport("beginPageRelative", WasmDrawingInterop.Module)]
    internal static partial bool BeginPageRelative(JSObject session, double width, double height, double[] columns, double[] rows, double[] cells);
}
