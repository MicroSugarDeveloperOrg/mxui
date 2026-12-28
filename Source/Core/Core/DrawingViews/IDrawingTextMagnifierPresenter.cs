using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Replays prepared text in the same drawing host. No drawing context or
/// layout ownership transfers to the consumer, and no pixel capture is required.</summary>
public interface IDrawingTextMagnifierSource : IDrawingElement
{
    bool TryDrawMagnifiedText(IDrawingContext context, IDrawingElement presenter,
        Rect viewport, Point samplePoint, double zoomFactor, out Rect caretBounds);
}

/// <summary>Optional template part for a text selection magnifier.</summary>
public interface IDrawingTextMagnifierPresenter : IDrawingElement
{
    IDisposable Attach(IDrawingTextMagnifierPresentationContext context);
}

public interface IDrawingTextMagnifierPresentationContext
{
    bool IsActive { get; }
    bool TryDraw(IDrawingContext context, IDrawingElement presenter, Rect viewport, out Rect caretBounds);
}
