using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional visual composition state for drawing elements. Elements without it use identity transform and ZIndex 0.</summary>
public interface IDrawingVisualState
{
    /// <summary>Post-layout local transform around the element's top-left origin. Does not affect measure or arrange.</summary>
    DrawingTransform RenderTransform { get; set; }
    /// <summary>Sibling paint order; larger values paint later and hit-test first. Equal values keep collection order.</summary>
    int ZIndex { get; set; }
}
