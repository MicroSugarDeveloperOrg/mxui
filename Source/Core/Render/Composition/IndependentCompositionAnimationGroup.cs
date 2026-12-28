namespace MicroSugar.Mxui.Rendering.Composition;

[Flags]
public enum IndependentCompositionGroupGuarantees
{
    None = 0, CommonTimeOrigin = 1, AtomicStart = 2, AtomicPauseResume = 4,
    AtomicCancelAndRestore = 8, LayerLocalTopLeft = 16, ExactTranslationPixels = 32,
    ExactTranslation = 63,
    /// <summary>Scaling a snapshot preserves shared rerasterization, including text,
    /// image sampling and effect radii at every intermediate scale, not just endpoints.</summary>
    ExactAxisAlignedScalePixels = 64,
    ExactAxisAlignedTransform = 127,
    /// <summary>The layer projects its snapshot with the exact homography of the sampled angles, depth and center
    /// (perspective-correct bilinear sampling, the same as the shared projection layer), not an approximation.</summary>
    ExactProjectionPixels = 128,
    /// <summary>Common time origin, atomic start / pause / cancel, layer-local top-left and exact projection sampling.
    /// A projection always resamples the snapshot, so fractional-translation pixel equality (ExactTranslationPixels)
    /// is not part of it.</summary>
    ExactProjection = CommonTimeOrigin | AtomicStart | AtomicPauseResume | AtomicCancelAndRestore | LayerLocalTopLeft | ExactProjectionPixels
}

/// <summary>Optional FEATURE declaration. Scalar animation support does not imply these guarantees.
/// ExactTranslationPixels includes the same DPI, fractional translation, sampling and effect/ink
/// behavior as shared painting, not merely the ability to move a bitmap.</summary>
public interface IIndependentCompositionGroupCapabilitiesProvider
{
    IndependentCompositionGroupGuarantees GroupGuarantees { get; }
}

/// <summary>Optional LAYER operation. Install all baselines and curves in one transaction with
/// one logical time origin. Pause/resume/cancel operate on the complete group, including held
/// members. Dispose restores every baseline atomically. Failure publishes no partial group.
/// Offsets are logical DIPs relative to Bounds.TopLeft; the pixel alignment is already in Bounds.
/// Implementations must not rescale that alignment, retain painters, or expose intermediate pixels.</summary>
public interface IIndependentCompositionGroupLayer : IIndependentCompositionLayer
{
    IIndependentCompositionAnimation StartAnimationGroup(IndependentCompositionAnimationGroup group);
}

/// <summary>Immutable whole-group request. Different member durations share the same origin;
/// a completed member's fill/baseline survives group pause/resume. No application delegates.</summary>
public sealed class IndependentCompositionAnimationGroup
{
    public IReadOnlyList<IndependentDoubleAnimation> Animations { get; }
    public IReadOnlyList<IndependentCompositionBaseline> Baselines { get; }
    /// <summary>Install at phase zero without advancing time, as part of the same atomic start.</summary>
    public bool StartsPaused { get; }
    public IndependentCompositionAnimationGroup(IReadOnlyList<IndependentDoubleAnimation> animations,
        IReadOnlyList<IndependentCompositionBaseline> baselines, bool startsPaused = false)
    {
        if (animations is null) throw new ArgumentNullException(nameof(animations));
        if (baselines is null) throw new ArgumentNullException(nameof(baselines));
        // Bounded by the distinct layer properties: 2D groups use at most 6, a projection group 8 (angles, depth,
        // center, offsets, opacity); duplicates are rejected below.
        if (animations.Count == 0 || animations.Count > 11 || baselines.Count != animations.Count)
            throw new ArgumentException("A bounded group requires exactly one baseline for every member.");
        var curves = new IndependentDoubleAnimation[animations.Count];
        var values = new IndependentCompositionBaseline[baselines.Count];
        var properties = new HashSet<CompositionProperty<double>>();
        for (var i = 0; i < curves.Length; i++)
        {
            curves[i] = animations[i] ?? throw new ArgumentException("Null group member.", nameof(animations));
            if (!properties.Add(curves[i].Property)) throw new ArgumentException("Duplicate group property.", nameof(animations));
        }
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = baselines[i] ?? throw new ArgumentException("Null group baseline.", nameof(baselines));
            if (!properties.Remove(values[i].Property)) throw new ArgumentException("Missing or duplicate group baseline.", nameof(baselines));
        }
        Animations = Array.AsReadOnly(curves); Baselines = Array.AsReadOnly(values); StartsPaused = startsPaused;
    }
}
