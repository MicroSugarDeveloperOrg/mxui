using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Pure bounded preflight. Bounds include transformed descendants and all effects,
/// but exclude the root's animated opacity. No renderer, pixels or tree mutations are retained.</summary>
public sealed class DrawingSubtreeSnapshotAnalysis
{
    public bool IsEligible { get; }
    public string Reason { get; }
    public Rect LocalBounds { get; }
    public Rect SurfaceBounds { get; }
    internal DrawingSubtreeSnapshotAnalysis(bool eligible, string reason, Rect local = default, Rect surface = default)
    { IsEligible = eligible; Reason = reason; LocalBounds = local; SurfaceBounds = surface; }
}

internal static class DrawingSubtreeSnapshot
{
    internal static DrawingSubtreeSnapshotAnalysis Analyze(DrawingScene scene, DrawingElement target, DrawingTransformSnapshotPlan? translation = null, bool liveOpacity = false)
    {
        DrawingSubtreeSnapshotAnalysis Fail(string reason) => new(false, reason);
        var liveInput = liveOpacity || translation?.LiveInput == true;
        if (ReferenceEquals(target, scene)) return Fail("The scene itself cannot be replaced by a native overlay.");
        var pending = new Stack<IDrawingElement>(); var seen = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        pending.Push(target);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (!seen.Add(node) || seen.Count > 1024 || node is not DrawingElement element || node.IsDisposed)
                return Fail("Unknown or oversized snapshot subtree.");
            if (!liveInput && (element.Focusable || node is IDrawingSemanticElement || ReferenceEquals(node, target) && element.IsHitTestVisible))
                return Fail("Interactive or semantic content must remain shared.");
            if (translation is { IsProjection: true, LiveInput: true } && node is ITextCaretSource)
                return Fail("Projected text editors have no presented caret geometry; keep this subtree shared.");
            if (translation?.LiveInput == true && node is ITextCaretSource &&
                scene.GetRenderFeature<IRenderSurfacePresentedTextInputFeature>() is not { IsBound: true })
                return Fail("Moving text editors require a native IME-anchor bridge; keep this subtree shared.");
            if (element.CompositionVisual is { IsDisposed: false })
                return Fail("A retained presentation handle can change independently of element content; keep this subtree live and shared.");
            if (scene.Animations.HasWorkFor(element)) return Fail("A live subtree animation cannot be frozen.");
            if (node is ICompositionContentRequirementsProvider { CompositionRequirements: not CompositionContentRequirements.None })
                return Fail("Frame-dependent content must stay in its shared scene driver.");
            if (node is IDrawingContainer container)
            {
                if (container.Children is not DrawingElementCollection children || children.Count > 1024 - seen.Count - pending.Count)
                    return Fail("Snapshot paint order must be bounded and observable.");
                foreach (var child in children)
                {
                    if (!ReferenceEquals(child.VisualParent, element)) return Fail("Snapshot membership is inconsistent.");
                    pending.Push(child);
                }
            }
        }
        // A projection snapshot captures the flat subtree; its layer applies the projection.
        var captured = translation?.IsProjection == true ? DrawingEffectBounds.TryCalculateSource(target, scene.EffectHandlers, out var local)
            : DrawingEffectBounds.TryCalculate(target, scene.EffectHandlers, out local);
        if (!captured || !Valid(local) || local.IsEmpty)
            return Fail("Complete snapshot ink/effect bounds are unknown or empty.");
        double x = local.X, y = local.Y; var ancestors = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        for (IDrawingElement? node = target; !ReferenceEquals(node, scene); node = node.VisualParent)
        {
            if (node is null || !ancestors.Add(node) || ancestors.Count > 1024) return Fail("The target does not belong to this scene.");
            x += node.LayoutRect.X; y += node.LayoutRect.Y;
        }
        var bounds = new Rect(x, y, local.Width, local.Height);
        if (scene.SurfaceInfo is { } info)
        {
            var aligned = AlignPixels(bounds, info);
            local = new Rect(local.X + aligned.X - bounds.X, local.Y + aligned.Y - bounds.Y, aligned.Width, aligned.Height);
            bounds = aligned;
        }
        translation?.SetLayoutOrigin(bounds.X - local.X, bounds.Y - local.Y);
        var publication = DrawingCompositionPublication.ForSubtree(bounds, local, liveOpacity, translation?.LiveInput == true);
        if (translation is not null) publication = publication.WithTransform(translation);
        var analysis = publication.Analyze(target, scene.SurfaceInfo);
        return new(analysis.IsEligible, analysis.Explanation, local, bounds);
    }
    internal static Rect AlignPixels(Rect bounds, RenderSurfaceInfo info)
    {
        var left = Math.Floor(bounds.Left * info.ScaleX);
        var top = Math.Floor(bounds.Top * info.ScaleY);
        return new(left / info.ScaleX, top / info.ScaleY,
            (Math.Ceiling(bounds.Right * info.ScaleX) - left) / info.ScaleX,
            (Math.Ceiling(bounds.Bottom * info.ScaleY) - top) / info.ScaleY);
    }
    private static bool Valid(Rect rect) => Finite(rect.X) && Finite(rect.Y) && Finite(rect.Right) && Finite(rect.Bottom) &&
        Finite(rect.Width) && Finite(rect.Height) && rect.Width >= 0 && rect.Height >= 0;
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
