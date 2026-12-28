namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Optional immediate-mode image-fill capability. Implementations sample decoded
/// <see cref="DrawingImage"/> resources and must clip overflowing projections to the intersection
/// of the supplied brush bounds and the filled shape. Pixels outside that viewport are transparent.
/// </summary>
public interface IImageBrushDrawingContext : IDrawingContext
{
    void FillRectangle(Rect bounds, DrawingImageBrush brush);

    /// <summary>
    /// Fills a path using an explicit image brush viewport, independent of path tight bounds.
    /// The viewport is also the image fill's outer clip.
    /// </summary>
    void FillPath(
        DrawingPath path,
        Rect brushBounds,
        DrawingImageBrush brush,
        DrawingFillRule fillRule = DrawingFillRule.NonZero);
}
