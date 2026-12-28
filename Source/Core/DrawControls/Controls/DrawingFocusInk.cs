using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

internal interface IDrawingFocusInkSource
{
    Rect? FocusInkBounds { get; }
}

internal static class DrawingFocusInk
{
    internal static Rect? GetBounds(IDrawingElement focus)
    {
        if (focus is not DrawingTemplatedControl { TemplateRoot: { } root } owner) return null;

        var bounds = new Rect(0, 0, focus.LayoutRect.Width, focus.LayoutRect.Height);
        var found = false;
        Visit(root, DrawingTransform.Identity);
        return found ? bounds : (Rect?)null;

        void Visit(IDrawingElement part, DrawingTransform parent)
        {
            if (part.IsDisposed || !part.IsVisible || !ReferenceEquals(DrawingTree.GetTemplateOwner(part), owner)) return;
            var frame = part.LayoutRect;
            var transform = parent.Concat(DrawingTransform.Translation(frame.X, frame.Y)).Concat(DrawingPresentation.GetTransform(part));
            if (part is IDrawingFocusInkSource { FocusInkBounds: { } ink })
            {
                // The outline may still be animating its opacity after keyboard focus.
                // Reveal its eventual ink, in the focused element's coordinate space.
                var a = transform.TransformPoint(new Point(ink.Left, ink.Top));
                var b = transform.TransformPoint(new Point(ink.Right, ink.Top));
                var c = transform.TransformPoint(new Point(ink.Left, ink.Bottom));
                var d = transform.TransformPoint(new Point(ink.Right, ink.Bottom));
                var left = Math.Min(bounds.Left, Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)));
                var right = Math.Max(bounds.Right, Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)));
                var top = Math.Min(bounds.Top, Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y)));
                var bottom = Math.Max(bounds.Bottom, Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y)));
                bounds = new Rect(left, top, right - left, bottom - top);
                found = true;
            }

            if (part is IDrawingContainer container)
                foreach (var child in DrawingElementCollection.SnapshotOf(container.Children))
                    if (ReferenceEquals(child.VisualParent, part)) Visit(child, transform);
        }
    }
}
