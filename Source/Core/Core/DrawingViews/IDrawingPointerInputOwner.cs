namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional input boundary for a control whose passive visual content
/// participates in its pointer interaction. The scene retains physical hit testing
/// for clipping and routes activation/capture to the nearest such owner. A nested
/// focusable control or another input owner keeps its own interaction.</summary>
public interface IDrawingPointerInputOwner : IDrawingElement
{
    bool OwnsPointerInput { get; }
}
