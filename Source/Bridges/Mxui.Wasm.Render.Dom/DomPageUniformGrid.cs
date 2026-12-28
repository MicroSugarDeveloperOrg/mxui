using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession
{
    private IDrawingNativeChildLayoutScope? TryBeginPageUniformGrid(DrawingUniformGrid panel)
    {
        if (ContentIdentities is not { } identities || !IsPagePanel(panel) ||
            panel.LayoutRect is not { Width: > 0, Height: > 0 } bounds) return null;

        var indices = new Dictionary<IDrawingElement, int>(ReferenceEqualityComparer.Instance);
        var cells = new List<double>(panel.Children.Count * 9);
        int? layer = null;
        foreach (var child in panel.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, panel)) continue;
            if (child is not DrawingElement element || !element.TryGetArrangedSlot(out var logicalSlot) ||
                layer is { } z && element.ZIndex != z) return null;
            layer = element.ZIndex;

            var slot = DrawingFlowLayout.ConvertSlot(panel, logicalSlot);
            var layout = child.LayoutRect;
            indices.Add(child, indices.Count);
            cells.Add(identities.GetId(child));
            cells.Add(0); // Column and row depend on the final visible count.
            cells.Add(0);
            cells.Add(1);
            cells.Add(1);
            cells.Add(layout.X - slot.X);
            cells.Add(layout.Y - slot.Y);
            cells.Add(layout.Width);
            cells.Add(layout.Height);
        }
        if (indices.Count == 0) return null;

        var (rows, columns, first) = panel.GetCellLayout(indices.Count);
        for (var index = 0; index < indices.Count; index++)
        {
            cells[index * 9 + 1] = (index + first) % columns + 1;
            cells[index * 9 + 2] = (index + first) / columns + 1;
        }
        var cellData = cells.ToArray();
        return new PageLayoutScope(this, indices, () => DomInterop.BeginPageUniformGrid(ImmediateSession,
            bounds.Width, bounds.Height, panel.ColumnSpacing, panel.RowSpacing, DrawingFlowLayout.IsRightToLeft(panel),
            columns, rows, cellData));
    }
}

internal static partial class DomInterop
{
    [JSImport("beginPageUniformGrid", WasmDrawingInterop.Module)]
    internal static partial bool BeginPageUniformGrid(JSObject session, double width, double height, double columnGap, double rowGap,
        bool rightToLeft, int columns, int rows, double[] cells);
}
