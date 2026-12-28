using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Optional non-solid fill capability. The brush is sampled in the supplied bounds' local box:
/// relative gradient coordinates map to that box before the current transform is applied.
/// Implementations must reject a brush type they cannot represent; they must not silently choose a
/// solid stop or a different gradient geometry.
/// </summary>
public interface IBrushDrawingContext : IDrawingContext
{
    void FillRectangle(Rect bounds, Brush brush);
    /// <summary>Fills a path using an explicit local brush box; the box is not inferred from curve bounds.</summary>
    void FillPath(DrawingPath path, Rect brushBounds, Brush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero);
}
