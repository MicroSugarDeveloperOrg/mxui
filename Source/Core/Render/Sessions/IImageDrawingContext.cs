namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Optional image drawing capability. Source rectangles use decoded image pixels; destination
/// rectangles use logical surface pixels and obey the current transform, clip and source-over mode.
/// </summary>
public interface IImageDrawingContext
{
    /// <summary>Draws a rectangular portion of an immutable RGBA image using linear sampling.</summary>
    void DrawImage(DrawingImage image, Rect source, Rect destination);
}
