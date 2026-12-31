using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement : IDrawingPresentationState, IDrawingCompositionParticipant, IDrawingPresentationClip
{
    internal CompositionContainerVisual? CompositionVisual { get; set; }
    internal long DrawingContentVersion { get; private set; }
    DrawingTransform IDrawingPresentationState.PresentationTransform
        => CompositionVisual is { IsDisposed: false } visual ? visual.Transform : DrawingTransform.Identity;
    double IDrawingPresentationState.PresentationOpacity
        => this is DrawingPopup { ExitCompleted: true } ? 0 :
            CompositionVisual is { IsDisposed: false } visual ? visual.Opacity : 1;
    Rect? IDrawingPresentationClip.PresentationClip => CompositionVisual is { IsDisposed: false } visual ? visual.Clip : null;
    long IDrawingRenderRevision.DrawingContentVersion => DrawingContentVersion;
    CompositionContainerVisual? IDrawingCompositionParticipant.CompositionVisual { get => CompositionVisual; set => CompositionVisual = value; }
    bool IDrawingCompositionParticipant.CacheDrawingCommands => DrawingComposition.GetCacheMode(this) != DrawingCompositionCacheMode.None;
    private void InvalidateCompositionContent() => DrawingContentVersion++;
}
