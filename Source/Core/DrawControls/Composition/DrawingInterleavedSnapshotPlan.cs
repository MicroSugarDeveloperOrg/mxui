using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Later paint slots remain complete groups. Nothing is reordered within an alpha,
/// clip or effect boundary. Earlier shared slots stay on the scene's ordinary surface.</summary>
internal static class DrawingInterleavedSnapshotPlan
{
    internal sealed record Slot(DrawingElement Element, Rect Local, Rect Surface, Rect Clip, double Opacity);
    internal static Slot[]? Analyze(DrawingScene scene, DrawingElement target, Action<string>? report = null)
    {
        Slot[]? Fail(string reason) { report?.Invoke(reason); return null; }
        if (scene.SurfaceInfo is not { } info ||
            scene.GetRenderFeature<IRenderSurfaceIndependentCompositionTreeFeature>() is not IRenderSurfaceIndependentCompositionContentFeature ||
            scene.GetRenderFeature<IRenderSurfaceIndependentCompositionActivationFeature>() is null)
            return Fail("Interleaved publication requires a live tree and atomic content consumer.");
        var slots = new List<Slot>(); var seen = new HashSet<IDrawingElement>(); var budget = 1024;
        IDrawingElement child = target;
        while (!ReferenceEquals(child, scene))
        {
            if (child.VisualParent is not DrawingElement parent || !seen.Add(parent) ||
                parent is not IDrawingContainer { Children: DrawingElementCollection children } || children.Count > budget ||
                !DrawingPresentation.GetTransform(parent).IsIdentity || DrawingPresentation.GetOpacity(parent) != 1 ||
                parent.Clip is not null || parent.Effects.Count != 0 || parent.ClipToBounds && !parent.CornerRadius.IsZero)
                return Fail("An interleaved ancestor has an unsupported transform, group opacity, clip or paint collection.");
            budget -= children.Count;
            var found = false;
            foreach (var sibling in children.GetPaintOrder())
            {
                if (!ReferenceEquals(sibling.VisualParent, parent)) return Fail("Interleaved membership changed.");
                if (ReferenceEquals(child, sibling)) { found = true; continue; }
                if (!found || !sibling.IsVisible || sibling.IsDisposed) continue;
                if (slots.Count == 15 || sibling is not DrawingElement element ||
                    !DrawingPresentation.GetTransform(element).IsIdentity || !StaticSubtree(scene, element, ref budget) ||
                    !DrawingEffectBounds.TryCalculate(element, scene.EffectHandlers, out var local) || local.IsEmpty ||
                    DrawingVisualGeometry.GetBounds(scene, element, local) is not { } surface) return Fail("A later paint slot has live animation, unknown ink, excessive complexity or an unsupported transform.");
                surface = DrawingSubtreeSnapshot.AlignPixels(surface, info);
                var origin = DrawingVisualGeometry.GetBounds(scene, element, new Rect(0, 0, 1, 1));
                if (origin is null) return Fail("A later paint slot has no scene origin.");
                local = new(surface.X - origin.Value.X, surface.Y - origin.Value.Y, surface.Width, surface.Height);
                var clip = new Rect(info.LogicalSize);
                for (IDrawingElement? ancestor = parent; ancestor is DrawingElement owner; ancestor = ancestor.VisualParent)
                {
                    if (owner.ClipToBounds && DrawingVisualGeometry.GetBounds(scene, owner, new Rect(0, 0, owner.LayoutRect.Width, owner.LayoutRect.Height)) is { } bounds)
                        clip = DrawingEffectBounds.Intersect(clip, bounds);
                    if (ReferenceEquals(owner, scene)) break;
                }
                slots.Add(new(element, local, surface, new Rect(clip.X - surface.X, clip.Y - surface.Y, clip.Width, clip.Height), DrawingPresentation.GetOpacity(element)));
            }
            if (!found) return Fail("The target is absent from its parent's paint order.");
            child = parent;
        }
        return slots.ToArray();
    }
    private static bool StaticSubtree(DrawingScene scene, DrawingElement root, ref int budget)
    {
        var pending = new Stack<IDrawingElement>(); var seen = new HashSet<IDrawingElement>(); pending.Push(root);
        while (pending.Count != 0)
        {
            var node = pending.Pop();
            if (--budget < 0 || !seen.Add(node) || node is not DrawingElement element || node.IsDisposed ||
                element.CompositionVisual is { IsDisposed: false } || scene.Animations.HasWorkFor(element) ||
                node is ICompositionContentRequirementsProvider { CompositionRequirements: not CompositionContentRequirements.None }) return false;
            if (node is IDrawingContainer container)
                foreach (var descendant in container.Children)
                { if (!ReferenceEquals(descendant.VisualParent, node)) return false; pending.Push(descendant); }
        }
        return true;
    }
}
