using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession
{
    private IDrawingNativeChildLayoutScope? TryBeginPageStack(DrawingStack stack)
    {
        if (ContentIdentities is not { } identities ||
            (stack.GetType() != typeof(DrawingStack) && !IsStandardItemsControl(stack)) ||
            stack is DrawingItemsControl { ItemsPanelRoot: not null } ||
            stack.LayoutRect is not { Width: > 0, Height: > 0 } size) return null;
        var interactiveTemplate = IsInteractiveTemplatePanel(stack);
        if (!interactiveTemplate && !IsPagePanel(stack)) return null;

        var horizontal = stack.Orientation == Orientation.Horizontal;
        var indices = new Dictionary<IDrawingElement, int>(ReferenceEqualityComparer.Instance);
        var tracks = new List<double>(stack.Children.Count * 6);
        double offset = 0;
        int? zIndex = null;
        foreach (var child in stack.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, stack)) continue;
            // Flex order must match scene paint order even when ink extends outside its track.
            var layer = child is IDrawingVisualState state ? state.ZIndex : 0;
            if (zIndex is { } expected && layer != expected) return null;
            zIndex = layer;
            var layout = child.LayoutRect;
            var extent = horizontal ? child.DesiredSize.Width : child.DesiredSize.Height;
            var x = horizontal ? layout.X - offset : layout.X;
            var y = horizontal ? layout.Y : layout.Y - offset;
            if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(extent) ||
                !double.IsFinite(layout.Width) || !double.IsFinite(layout.Height)) return null;

            indices.Add(child, indices.Count);
            tracks.Add(identities.GetId(child));
            tracks.Add(extent);
            tracks.Add(x);
            tracks.Add(y);
            tracks.Add(layout.Width);
            tracks.Add(layout.Height);
            offset += extent + stack.Spacing;
        }
        if (indices.Count == 0) return null;
        var sizes = tracks.ToArray();
        return new PageLayoutScope(this, indices,
            () => DomInterop.BeginPageStack(ImmediateSession, size.Width, size.Height, stack.Spacing, horizontal, sizes, false, interactiveTemplate));
    }

    private static bool IsStandardItemsControl(IDrawingElement element) => element.GetType() == typeof(DrawingItemsControl);

    private static bool IsPagePanel(DrawingPanel panel)
    {
        // Templates and custom arrange overrides have their own presentation contracts.
        for (IDrawingElement? node = panel; node is not null; node = node.VisualParent)
        {
            if (node.TemplatedParent is not null &&
                (node.VisualParent is not DrawingItemsControl items || !IsStandardItemsControl(items) ||
                 !ReferenceEquals(items.ItemsPanelRoot, node))) return false;
            if (node is DrawingStack stack && stack.GetType() != typeof(DrawingStack) && !IsStandardItemsControl(stack) ||
                node is DrawingDockPanel dock && dock.GetType() != typeof(DrawingDockPanel) ||
                node is DrawingWrapPanel wrap && wrap.GetType() != typeof(DrawingWrapPanel) ||
                node is DrawingUniformGrid uniform && uniform.GetType() != typeof(DrawingUniformGrid) ||
                node is DrawingCanvas canvas && canvas.GetType() != typeof(DrawingCanvas) ||
                node is DrawingRelativePanel relative && relative.GetType() != typeof(DrawingRelativePanel) ||
                node is not (DrawingStack or DrawingGrid or DrawingBorder or DrawingDockPanel or DrawingWrapPanel or DrawingUniformGrid or DrawingCanvas or DrawingRelativePanel)) return false;
            if (node.VisualParent is DrawingUserControl page)
                return page.Children.Count == 1 && ReferenceEquals(page.Children[0], node);
        }
        return false;
    }

    private sealed class PageLayoutScope(WasmDrawingSession session, Dictionary<IDrawingElement, int> indices,
        Func<bool> begin) : IDrawingNativeChildLayoutScope
    {
        private bool _attempted, _entered;

        public IDisposable? BeginChild(IDrawingElement child)
        {
            if (!indices.TryGetValue(child, out var index)) return null;
            if (!_attempted)
            {
                _attempted = true;
                _entered = begin();
            }
            if (!_entered) return null;
            DomInterop.BeginInteractiveTemplateChild(session.ImmediateSession, index);
            return new ChildScope(session);
        }

        public void Dispose()
        {
            if (!_entered) return;
            _entered = false;
            DomInterop.EndInteractiveTemplate(session.ImmediateSession);
        }
    }
}

internal static partial class DomInterop
{
    [JSImport("beginPageStack", WasmDrawingInterop.Module)]
    internal static partial bool BeginPageStack(JSObject session, double width, double height,
        double gap, bool horizontal, double[] tracks, bool disclosure, bool interactiveTemplate);
}
