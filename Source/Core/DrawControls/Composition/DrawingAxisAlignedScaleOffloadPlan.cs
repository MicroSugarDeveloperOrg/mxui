using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Snapshot scale/translation geometry qualification, not proof that bitmap scaling
/// equals shared rerasterization. Native selection separately requires explicit pixel guarantees.</summary>
public sealed class DrawingAxisAlignedScaleOffloadPlan
{
    private readonly DrawingTransformSnapshotPlan _plan;
    private DrawingAxisAlignedScaleOffloadPlan(DrawingTransformSnapshotPlan plan) => _plan = plan;
    public bool IsEligible => _plan.IsEligible;
    public string Reason => _plan.Reason;
    public Rect LocalBounds => _plan.LocalBounds;
    public Rect SurfaceBounds => _plan.SurfaceBounds;
    public Rect MovementBounds => _plan.MovementBounds;
    public IReadOnlyList<IndependentDoubleAnimation> Requests => _plan.Requests;
    public IReadOnlyList<IndependentCompositionBaseline> Baselines => _plan.Baselines;
    public static DrawingAxisAlignedScaleOffloadPlan Analyze(DrawingScene scene, DrawingElement target,
        IReadOnlyList<DrawingStyleAnimation> declarations) => new(DrawingTransformSnapshotPlan.Analyze(scene, target, declarations, true));
    public IndependentCompositionSelection SelectBackend(IRenderSurfaceIndependentCompositionFeature? independent,
        IRenderSurfaceNativeCompositionFeature? native = null) => _plan.SelectBackend(independent, native);
}
