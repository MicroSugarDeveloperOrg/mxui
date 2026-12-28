using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional styled-path capability; query the session context with a type check.
/// Styles apply to this call only and do not change subsequent default strokes or lines.</summary>
public interface IStyledStrokeDrawingContext : IDrawingContext
{
    void StrokePath(DrawingPath path, Color color, DrawingStrokeStyle style);
}
