using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession
{
    private IDrawingNativeChildLayoutScope? TryBeginPageWrap(DrawingWrapPanel panel)
    {
        var interactiveTemplate = IsInteractiveTemplatePanel(panel);
        if (ContentIdentities is not { } identities || !interactiveTemplate && !IsPagePanel(panel) ||
            panel.LayoutRect is not { Width: > 0, Height: > 0 } size) return null;

        var indices = new Dictionary<IDrawingElement, int>(ReferenceEqualityComparer.Instance);
        var items = new List<double>(panel.Children.Count * 7);
        int? layer = null;
        foreach (var child in panel.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, panel)) continue;
            if (child is not DrawingElement element || !element.TryGetArrangedSlot(out var logicalSlot) ||
                layer is { } z && element.ZIndex != z) return null;
            layer = element.ZIndex;

            // Flex wraps the occupied sizes. The element's own alignment and
            // margins stay relative to the resulting item box.
            var slot = DrawingFlowLayout.ConvertSlot(panel, logicalSlot);
            var layout = child.LayoutRect;
            indices.Add(child, indices.Count);
            items.Add(identities.GetId(child));
            items.Add(slot.Width);
            items.Add(slot.Height);
            items.Add(layout.X - slot.X);
            items.Add(layout.Y - slot.Y);
            items.Add(layout.Width);
            items.Add(layout.Height);
        }
        if (indices.Count == 0) return null;
        var layoutItems = items.ToArray();
        return new PageLayoutScope(this, indices, () => DomInterop.BeginPageWrap(ImmediateSession,
            size.Width, size.Height, panel.ItemSpacing, panel.LineSpacing, panel.Orientation == Orientation.Horizontal,
            DrawingFlowLayout.IsRightToLeft(panel), (int)panel.ItemsAlignment, layoutItems, interactiveTemplate));
    }
}

internal static partial class DomInterop
{
    [JSImport("beginPageWrap", WasmDrawingInterop.Module)]
    internal static partial bool BeginPageWrap(JSObject session, double width, double height, double itemGap, double lineGap,
        bool horizontal, bool rightToLeft, int alignment, double[] items, bool interactiveTemplate);
}
