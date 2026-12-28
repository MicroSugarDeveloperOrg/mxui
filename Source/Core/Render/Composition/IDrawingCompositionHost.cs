using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Optional generation-scoped presentation bridge. Borrowed visuals expire on surface change or detach.</summary>
public interface IDrawingCompositionHost : IDrawingRoot
{
    CompositionContainerVisual? GetCompositionVisual(IDrawingElement element);
    event EventHandler? CompositionSurfaceChanging;
}

/// <summary>Explicit opt-in to composition presentation. Implementations must apply the borrowed visual's presentation state.</summary>
public interface IDrawingCompositionParticipant : IDrawingPresentationState
{
    CompositionContainerVisual? CompositionVisual { get; set; }
    bool CacheDrawingCommands { get; }
}
