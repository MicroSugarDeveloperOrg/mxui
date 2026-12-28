using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Pure translation snapshot geometry proof. Does not retain a target or allocate pixels;
/// backend selection still requires the complete synchronization and raster equivalence contract.</summary>
public sealed class DrawingTranslationOffloadPlan
{
    private readonly DrawingTransformSnapshotPlan _plan;
    public DrawingTranslationOffloadPlan() => _plan = new();
    private DrawingTranslationOffloadPlan(DrawingTransformSnapshotPlan plan) => _plan = plan;
    public bool IsEligible => _plan.IsEligible;
    public string Reason => _plan.Reason;
    public Rect LocalBounds => _plan.LocalBounds;
    public Rect SurfaceBounds => _plan.SurfaceBounds;
    public Rect MovementBounds => _plan.MovementBounds;
    public IReadOnlyList<IndependentDoubleAnimation> Requests => _plan.Requests;
    public IReadOnlyList<IndependentCompositionBaseline> Baselines => _plan.Baselines;
    public static DrawingTranslationOffloadPlan Analyze(DrawingScene scene, DrawingElement target,
        IReadOnlyList<DrawingStyleAnimation> declarations) => new(DrawingTransformSnapshotPlan.Analyze(scene, target, declarations, false));
    public IndependentCompositionSelection SelectBackend(IRenderSurfaceIndependentCompositionFeature? independent,
        IRenderSurfaceNativeCompositionFeature? native = null) => _plan.SelectBackend(independent, native);
}
