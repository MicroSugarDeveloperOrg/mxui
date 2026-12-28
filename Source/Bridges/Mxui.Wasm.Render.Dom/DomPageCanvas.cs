using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession
{
    private IDrawingNativeChildLayoutScope? TryBeginPageCanvas(DrawingCanvas canvas)
    {
        if (ContentIdentities is not { } identities || !IsPagePanel(canvas) ||
            canvas.LayoutRect is not { Width: > 0, Height: > 0 } bounds) return null;

        var indices = new Dictionary<IDrawingElement, int>(ReferenceEqualityComparer.Instance);
        var slots = new List<double>(canvas.Children.Count * 6);
        foreach (var child in canvas.Children.GetPaintOrder())
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, canvas)) continue;
            if (child is not DrawingElement element || !element.TryGetArrangedSlot(out _)) return null;

            // Canvas uses physical edges even in RTL. Keep the effective edges
            // after the child alignment, margin and min/max size have resolved.
            var right = double.IsNaN(DrawingCanvas.GetLeft(element)) && !double.IsNaN(DrawingCanvas.GetRight(element));
            var bottom = double.IsNaN(DrawingCanvas.GetTop(element)) && !double.IsNaN(DrawingCanvas.GetBottom(element));
            var layout = child.LayoutRect;
            indices.Add(child, indices.Count);
            slots.Add(identities.GetId(child));
            slots.Add(right ? bounds.Width - layout.Right : layout.X);
            slots.Add(bottom ? bounds.Height - layout.Bottom : layout.Y);
            slots.Add(layout.Width);
            slots.Add(layout.Height);
            slots.Add((right ? 1 : 0) | (bottom ? 2 : 0));
        }
        if (indices.Count == 0) return null;
        var positions = slots.ToArray();
        return new PageLayoutScope(this, indices, () => DomInterop.BeginPageCanvas(ImmediateSession, bounds.Width, bounds.Height, positions));
    }
}

internal static partial class DomInterop
{
    [JSImport("beginPageCanvas", WasmDrawingInterop.Module)]
    internal static partial bool BeginPageCanvas(JSObject session, double width, double height, double[] slots);
}
