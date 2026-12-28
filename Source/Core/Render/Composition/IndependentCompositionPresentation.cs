namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Evidence used for a native presentation sample. None of these sources
/// guarantees physical scanout or substitutes for a GPU completion fence.</summary>
public enum IndependentCompositionSampleSource
{
    SubmittedFrame, NativeFrameStatistics, NativePresentationTree, BrowserComputedFrame, NativeAnimationController
}
/// <summary>Submission/presentation metadata, never framebuffer readback or a prediction
/// of future compositor time. Transform maps captured image-local DIP to surface DIP;
/// Source identifies the native observation and its precision boundary.</summary>
public readonly struct IndependentCompositionPresentation
{
    public long Frame { get; }
    public long Generation { get; }
    public DrawingTransform Transform { get; }
    public long ContentVersion { get; }
    public IndependentCompositionSampleSource Source { get; }
    public IndependentCompositionPresentation(long frame, long generation, DrawingTransform transform) : this(frame, generation, transform, 0) { }
    public IndependentCompositionPresentation(long frame, long generation, DrawingTransform transform, long contentVersion)
        : this(frame, generation, transform, contentVersion, IndependentCompositionSampleSource.SubmittedFrame) { }
    public IndependentCompositionPresentation(long frame, long generation, DrawingTransform transform, long contentVersion, IndependentCompositionSampleSource source)
    { Frame = frame; Generation = generation; Transform = transform; ContentVersion = contentVersion; Source = source; }
    /// <summary>A projected layer: <paramref name="projection"/> maps image-local DIP to surface DIP (Transform stays identity).</summary>
    public IndependentCompositionPresentation(long frame, long generation, DrawingProjectiveTransform projection, long contentVersion, IndependentCompositionSampleSource source)
        : this(frame, generation, DrawingTransform.Identity, contentVersion, source) => Projection = projection;
    /// <summary>The presented homography of a projected layer; null for an affine layer (use Transform).</summary>
    public DrawingProjectiveTransform? Projection { get; }
}
/// <summary>Projected layers report their presented homography (IndependentCompositionPresentation.Projection), so a
/// flipping control can keep receiving input on its presented plane.</summary>
public interface IIndependentCompositionPresentedProjectionCapabilities
{
    bool SupportsPresentedProjections { get; }
}
public interface IIndependentCompositionContentVersionLayer : IIndependentCompositionLayer
{
    long ContentVersion { get; }
}
public interface IIndependentCompositionPresentedInputCapabilities
{
    bool SupportsPresentedTransforms { get; }
}
/// <summary>A backend that can tell a processed commit from one that is visible. Until then a swap chain of the same
/// window may already show newer shared pixels.</summary>
internal interface IIndependentCompositionVisibilityLayer
{
    /// <summary>IsShown also proves that the last written opacity is on screen, so a new layer may be shown right after its
    /// publication. False when IsShown answers something narrower, or when a wrapper has no such layer inside.</summary>
    bool ConfirmsVisibility { get; }
    /// <summary>Everything committed so far, and every shared frame reported to MarkSharedFrame, is on screen.</summary>
    bool IsShown { get; }
    /// <summary>The shared surface was just painted. During a resize that can take longer to appear than a commit.</summary>
    void MarkSharedFrame();
    /// <summary>Names everything committed and marked so far. A moving layer is written all the time, so IsShown may stay false.</summary>
    long LastWrite { get; }
    bool IsOnScreen(long write);
}
/// <summary>A backend whose every write is a commit of its own. Steps that only make sense together run in one, because the
/// display may compose between two commits. Backends that commit once per UI dispatch do not need it.</summary>
internal interface IIndependentCompositionTransactionLayer
{
    void InOneCommit(Action action);
}
internal static class IndependentCompositionTransactions
{
    internal static void InOneCommit(this IIndependentCompositionLayer layer, Action action)
    { if (layer is IIndependentCompositionTransactionLayer transaction) transaction.InOneCommit(action); else action(); }
}
public interface IIndependentCompositionPresentationLayer : IIndependentCompositionPresentedInputCapabilities
{
    bool TryGetPresentation(out IndependentCompositionPresentation presentation);
}

/// <summary>Coalesced UI-thread notification to refresh native presentation metadata.
/// A notification is not itself proof of a new submission: callers query the layer.
/// Display-source observation does not invalidate scene pixels or drive native animation;
/// it stops when no relevant native motion/publication or subscriber remains.</summary>
public interface IRenderSurfacePresentationObserverFeature : IRenderSurfaceFeature
{
    IDisposable ObservePresentation(Action changed);
}

internal sealed class AtomicScenePresentation : IRenderSurfaceFeature
{
    internal static readonly AtomicScenePresentation Instance = new();
    internal Func<string?>? CheckHost { get; init; }
}
