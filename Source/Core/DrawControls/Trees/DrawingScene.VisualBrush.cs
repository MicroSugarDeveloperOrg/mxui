using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

// Visual brush support: content is painted inline from the live target; targets painted through a brush are
// remembered (weakly) so that damage inside one repaints the whole surface (brush users are not known per element).
// Unused (no visual brush painted) this costs one null / count check per recorded damage.
public sealed partial class DrawingScene
{
    private List<WeakReference<DrawingElement>>? _visualBrushTargets;

    internal void PaintVisualBrushContent(IDrawingContext context, DrawingElement target)
    {
        if (_activeSceneRenderer is null || SurfaceInfo is not { } info || target.IsDisposed) return;
        RegisterVisualBrushTarget(target);
        _activeSceneRenderer.PaintInline(context, target, info);
    }

    private void RegisterVisualBrushTarget(DrawingElement target)
    {
        var targets = _visualBrushTargets ??= new();
        for (var i = targets.Count - 1; i >= 0; i--)
        {
            if (!targets[i].TryGetTarget(out var known) || known.IsDisposed) { targets.RemoveAt(i); continue; }
            if (ReferenceEquals(known, target)) return;
        }
        targets.Add(new WeakReference<DrawingElement>(target));
    }

    private bool AffectsVisualBrush(IDrawingElement source)
    {
        var targets = _visualBrushTargets!;
        for (IDrawingElement? node = source; node is not null && !ReferenceEquals(node, this); node = node.VisualParent)
            for (var i = targets.Count - 1; i >= 0; i--)
            {
                if (!targets[i].TryGetTarget(out var target) || target.IsDisposed) { targets.RemoveAt(i); continue; }
                if (ReferenceEquals(target, node)) return true;
            }
        return false;
    }
}
