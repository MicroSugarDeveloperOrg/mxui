using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>These are additive decorations, not replacements for the target's shared drawing.</summary>
public enum DrawingCompositionPlacement { SurfaceOverlay, TargetOverlay }

/// <summary>Explicit painter promises. An opaque delegate cannot be inspected for these facts.</summary>
[Flags]
public enum DrawingCompositionSnapshotGuarantees
{
    None = 0, FixedPixels = 1, ExcludesTargetOpacity = 2, CompleteOutput = 4,
    FixedDecoration = 7,
    /// <summary>The publisher coordinates all native overlays and certifies that no other native
    /// layer can invalidate this target paint slot; a change requires explicit invalidation.</summary>
    ExclusiveNativeLayer = 8, All = 15
}

public enum DrawingCompositionPublicationReason
{
    Eligible, InvalidBounds, UnprovenSnapshot, UnprovenNativeStack, OutputOutsideSnapshot, SurfaceUnavailable,
    OutsideSurface, UnknownAncestry, HiddenTarget, UnsupportedTransform, AncestorOpacity,
    GeometryClip, ClippedOutput, EffectBoundary, SharedComposition, CoordinateMismatch,
    UnknownPaintOrder, LaterPaintedContent
}

/// <summary>Immutable result with no retained target, painter or native resource.
/// Eligibility is not backend readiness and does not suppress the target's shared pixels.</summary>
public sealed class DrawingCompositionPublicationAnalysis
{
    public DrawingCompositionPublicationReason Reason { get; }
    public bool IsEligible => Reason == DrawingCompositionPublicationReason.Eligible;
    public string Explanation => "Decoration publication: " + Reason;
    internal DrawingCompositionPublicationAnalysis(DrawingCompositionPublicationReason reason) => Reason = reason;
}

/// <summary>One fixed-pixel publisher contract. Bounds are surface DIPs; InkBounds are layer-local
/// DIPs including all shadow/blur output. Snapshot promises must be supplied explicitly.
/// SurfaceOverlay intentionally bypasses target ancestry clipping/stacking. TargetOverlay may
/// only add decoration at a proven final paint slot. Neither mode moves an existing control.</summary>
public sealed class DrawingCompositionPublication
{
    public Rect Bounds { get; }
    public Rect InkBounds { get; }
    public DrawingCompositionPlacement Placement { get; }
    public DrawingCompositionSnapshotGuarantees Guarantees { get; }
    internal Rect? SubtreeBounds { get; private set; }
    internal DrawingTransformSnapshotPlan? TransformPlan { get; private set; }
    internal bool LiveOpacity { get; private set; }
    internal bool LiveTransform { get; private set; }
    internal static DrawingCompositionPublication ForSubtree(Rect surface, Rect local, bool liveOpacity = false, bool liveTransform = false) => new(surface,
        new Rect(0, 0, local.Width, local.Height), DrawingCompositionPlacement.TargetOverlay,
        DrawingCompositionSnapshotGuarantees.All) { SubtreeBounds = local, LiveOpacity = liveOpacity, LiveTransform = liveTransform };
    internal DrawingCompositionPublication WithNativeExclusivity() => new(Bounds, InkBounds, Placement,
        Guarantees | DrawingCompositionSnapshotGuarantees.ExclusiveNativeLayer) { SubtreeBounds = SubtreeBounds, TransformPlan = TransformPlan, LiveOpacity = LiveOpacity, LiveTransform = LiveTransform };
    internal DrawingCompositionPublication WithTransform(DrawingTransformSnapshotPlan transform) => new(Bounds, InkBounds, Placement, Guarantees)
        { SubtreeBounds = SubtreeBounds, TransformPlan = transform, LiveOpacity = LiveOpacity, LiveTransform = LiveTransform };
    public DrawingCompositionPublication(Rect bounds, Rect inkBounds, DrawingCompositionPlacement placement,
        DrawingCompositionSnapshotGuarantees guarantees = DrawingCompositionSnapshotGuarantees.None)
    {
        if (placement is not DrawingCompositionPlacement.SurfaceOverlay and not DrawingCompositionPlacement.TargetOverlay)
            throw new ArgumentOutOfRangeException(nameof(placement));
        if ((guarantees & ~DrawingCompositionSnapshotGuarantees.All) != 0)
            throw new ArgumentOutOfRangeException(nameof(guarantees));
        Bounds = bounds; InkBounds = inkBounds; Placement = placement; Guarantees = guarantees;
    }

    /// <summary>Pure preflight; never calls a painter, creates a visual or mutates model values.
    /// A direct publisher without a scene must provide current host surface metrics.</summary>
    public DrawingCompositionPublicationAnalysis Analyze(DrawingElement target, RenderSurfaceInfo? surfaceInfo = null)
        => Analyze(target, surfaceInfo, allowUnhosted: false);

    internal DrawingCompositionPublicationAnalysis Analyze(DrawingElement target, RenderSurfaceInfo? surfaceInfo, bool allowUnhosted)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        DrawingCompositionPublicationAnalysis Result(DrawingCompositionPublicationReason reason) => new(reason);
        if (!Valid(Bounds) || Bounds.IsEmpty || !Valid(InkBounds) || InkBounds.IsEmpty)
            return Result(DrawingCompositionPublicationReason.InvalidBounds);
        if ((Guarantees & DrawingCompositionSnapshotGuarantees.FixedDecoration) != DrawingCompositionSnapshotGuarantees.FixedDecoration)
            return Result(DrawingCompositionPublicationReason.UnprovenSnapshot);
        if (Placement == DrawingCompositionPlacement.TargetOverlay &&
            (Guarantees & DrawingCompositionSnapshotGuarantees.ExclusiveNativeLayer) == 0)
            return Result(DrawingCompositionPublicationReason.UnprovenNativeStack);
        if (!Contains(new Rect(0, 0, Bounds.Width, Bounds.Height), InkBounds))
            return Result(DrawingCompositionPublicationReason.OutputOutsideSnapshot);
        var path = new List<DrawingElement>();
        var seen = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        DrawingScene? scene = null;
        for (IDrawingElement? node = target; node is not null; node = node.VisualParent)
        {
            if (!seen.Add(node) || seen.Count > 1024 || node is not DrawingElement element || node.IsDisposed)
                return Result(DrawingCompositionPublicationReason.UnknownAncestry);
            if (!node.IsVisible) return Result(DrawingCompositionPublicationReason.HiddenTarget);
            path.Add(element);
            if (node is DrawingScene root) { scene = root; break; }
        }
        if (scene is not null)
        {
            if (!scene.CanPublishIndependentComposition) return Result(DrawingCompositionPublicationReason.SurfaceUnavailable);
            surfaceInfo = scene.SurfaceInfo;
        }
        if (surfaceInfo is null)
        {
            if (!allowUnhosted || Placement != DrawingCompositionPlacement.SurfaceOverlay)
                return Result(DrawingCompositionPublicationReason.SurfaceUnavailable);
        }
        else if (!Contains(new Rect(surfaceInfo.LogicalSize), Bounds))
            return Result(DrawingCompositionPublicationReason.OutsideSurface);
        var movingBounds = Bounds;
        if (TransformPlan is { } translation)
        {
            if (Placement != DrawingCompositionPlacement.TargetOverlay || SubtreeBounds is null || surfaceInfo is null || !translation.MatchesTarget(target) ||
                !translation.TryGetMovementBounds(Bounds, surfaceInfo, out movingBounds)) return Result(DrawingCompositionPublicationReason.UnsupportedTransform);
            if (!Contains(new Rect(surfaceInfo.LogicalSize), movingBounds)) return Result(DrawingCompositionPublicationReason.OutsideSurface);
        }
        if (Placement == DrawingCompositionPlacement.SurfaceOverlay)
            return Result(DrawingCompositionPublicationReason.Eligible);
        // Native publication is above the shared surface, not insertable at an arbitrary tree slot.
        if (scene is null) return Result(DrawingCompositionPublicationReason.UnknownAncestry);
        if (scene.Compositor is { HasActiveAnimations: true })
            return Result(DrawingCompositionPublicationReason.SharedComposition);
        double x = 0, y = 0; var orderBudget = 1024;
        for (var i = path.Count - 1; i >= 0; i--)
        {
            var element = path[i];
            if (TransformPlan is not null && i > 0 && element.RenderTransformSource is not null)
                return Result(DrawingCompositionPublicationReason.UnsupportedTransform);
            if ((!(i == 0 && TransformPlan is not null) && !((IDrawingResolvedTransform)element).EffectiveRenderTransform.IsIdentity) ||
                !((IDrawingPresentationState)element).PresentationTransform.IsIdentity)
                return Result(DrawingCompositionPublicationReason.UnsupportedTransform);
            if (((IDrawingPresentationState)element).PresentationOpacity != 1 || i != 0 && element.Opacity != 1)
                return Result(DrawingCompositionPublicationReason.AncestorOpacity);
            if (element.Clip is not null && (i != 0 || SubtreeBounds is null)) return Result(DrawingCompositionPublicationReason.GeometryClip);
            if (element is IDrawingPresentationClip { PresentationClip: not null }) return Result(DrawingCompositionPublicationReason.GeometryClip);
            if (element.Effects.Count != 0 && (i != 0 || SubtreeBounds is null)) return Result(DrawingCompositionPublicationReason.EffectBoundary);
            if (element.CompositionVisual is { IsDisposed: false, Children.Count: > 0 })
                return Result(DrawingCompositionPublicationReason.SharedComposition);
            if (!ReferenceEquals(element, scene)) { x += element.LayoutRect.X; y += element.LayoutRect.Y; }
            if (!Finite(x) || !Finite(y)) return Result(DrawingCompositionPublicationReason.InvalidBounds);
            var viewport = new Rect(x, y, element.LayoutRect.Width, element.LayoutRect.Height);
            // The target's own clip is baked into a subtree capture. Outward pixel
            // alignment may add a transparent fractional-DIP guard outside that clip.
            if (!(i == 0 && SubtreeBounds is not null) && (element.ClipToBounds || ReferenceEquals(element, scene)) && !Contains(viewport, movingBounds))
                return Result(DrawingCompositionPublicationReason.ClippedOutput);
            if (i > 0)
            {
                if (element is not IDrawingContainer { Children: DrawingElementCollection children })
                    return Result(DrawingCompositionPublicationReason.UnknownPaintOrder);
                // Reject before sorting/allocating a snapshot of an arbitrarily large collection.
                if (children.Count > orderBudget) return Result(DrawingCompositionPublicationReason.UnknownPaintOrder);
                orderBudget -= children.Count;
                var order = children.GetPaintOrder(); var found = false;
                foreach (var child in order)
                {
                    if (!ReferenceEquals(child.VisualParent, element)) return Result(DrawingCompositionPublicationReason.UnknownPaintOrder);
                    if (ReferenceEquals(child, path[i - 1])) { found = true; continue; }
                    // Conservative: later visible siblings may draw outside their own layout rectangle.
                    if (found && !child.IsDisposed && child.IsVisible && (!LiveOpacity || MayOverlap(scene, child, movingBounds)) &&
                        (SubtreeBounds is null || DrawingInterleavedSnapshotPlan.Analyze(scene, target) is not { Length: > 0 }))
                        return Result(DrawingCompositionPublicationReason.LaterPaintedContent);
                }
                if (!found) return Result(DrawingCompositionPublicationReason.UnknownPaintOrder);
            }
        }
        var localBounds = SubtreeBounds ?? new Rect(0, 0, target.LayoutRect.Width, target.LayoutRect.Height);
        var expected = new Rect(x + localBounds.X, y + localBounds.Y, localBounds.Width, localBounds.Height);
        if (SubtreeBounds is not null)
        {
            // A projection layer captures the flat subtree and projects it itself.
            if (!(TransformPlan is { IsProjection: true } ? DrawingEffectBounds.TryCalculateSource(target, scene.EffectHandlers, out var current)
                : DrawingEffectBounds.TryCalculate(target, scene.EffectHandlers, out current)))
                return Result(DrawingCompositionPublicationReason.CoordinateMismatch);
            expected = DrawingSubtreeSnapshot.AlignPixels(new Rect(x + current.X, y + current.Y, current.Width, current.Height), surfaceInfo!);
        }
        if (!Bounds.Equals(expected))
            return Result(DrawingCompositionPublicationReason.CoordinateMismatch);
        return Result(DrawingCompositionPublicationReason.Eligible);
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static bool MayOverlap(DrawingScene scene, IDrawingElement child, Rect movingBounds)
    {
        if (child is not DrawingElement element || !DrawingEffectBounds.TryCalculate(element, scene.EffectHandlers, out var ink) ||
            DrawingVisualGeometry.GetBounds(scene, child, ink) is not { } bounds || !Valid(bounds)) return true;
        return bounds.Right > movingBounds.Left && bounds.Left < movingBounds.Right && bounds.Bottom > movingBounds.Top && bounds.Top < movingBounds.Bottom;
    }
    private static bool Valid(Rect rect) => Finite(rect.X) && Finite(rect.Y) &&
        Finite(rect.Width) && Finite(rect.Height) && Finite(rect.Right) &&
        Finite(rect.Bottom) && rect.Width >= 0 && rect.Height >= 0;
    private static bool Contains(Rect outer, Rect inner) => inner.Left >= outer.Left && inner.Top >= outer.Top &&
        inner.Right <= outer.Right && inner.Bottom <= outer.Bottom;
}
