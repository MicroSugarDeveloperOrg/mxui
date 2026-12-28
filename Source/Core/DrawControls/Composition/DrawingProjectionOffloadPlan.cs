using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>3D flip qualification: one fixed two-keyframe AngleX / AngleY curve of the target's single Rotate3DTransform
/// (about RenderTransformOrigin), non-interactive content, a sweep that stays in front of the viewer within the 2x
/// magnification envelope and inside every clipping ancestor. Not proof that a backend projects exactly: native
/// selection separately requires <see cref="IndependentCompositionGroupGuarantees.ExactProjection"/>.</summary>
public sealed class DrawingProjectionOffloadPlan
{
    private readonly DrawingTransformSnapshotPlan _plan;
    private DrawingProjectionOffloadPlan(DrawingTransformSnapshotPlan plan) => _plan = plan;
    public bool IsEligible => _plan.IsProjection && _plan.IsEligible;
    public string Reason => _plan.IsProjection || !_plan.IsEligible ? _plan.Reason : "ProjectiveTransform: the group has no projection declaration.";
    /// <summary>Flat (unprojected) captured subtree bounds, local and on the surface.</summary>
    public Rect LocalBounds => _plan.LocalBounds;
    public Rect SurfaceBounds => _plan.SurfaceBounds;
    /// <summary>Conservative union of the projected layer over the whole angle range, on the surface.</summary>
    public Rect MovementBounds => _plan.MovementBounds;
    public IReadOnlyList<IndependentDoubleAnimation> Requests => IsEligible ? _plan.Requests : Array.Empty<IndependentDoubleAnimation>();
    public IReadOnlyList<IndependentCompositionBaseline> Baselines => IsEligible ? _plan.Baselines : Array.Empty<IndependentCompositionBaseline>();
    public static DrawingProjectionOffloadPlan Analyze(DrawingScene scene, DrawingElement target,
        IReadOnlyList<DrawingStyleAnimation> declarations) => new(DrawingTransformSnapshotPlan.Analyze(scene, target, declarations, false));
    public IndependentCompositionSelection SelectBackend(IRenderSurfaceIndependentCompositionFeature? independent,
        IRenderSurfaceNativeCompositionFeature? native = null)
        => IsEligible ? _plan.SelectBackend(independent, native) : IndependentCompositionSelection.Shared(Reason);
}
