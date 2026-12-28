namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional selection geometry from the backend layout used to draw the text.
/// A range may occupy multiple visual rectangles (for example around bidirectional runs).
/// Coordinates are layout-local logical units; the range uses UTF-16 indices.</summary>
public interface ITextRangeGeometryContext : ITextHitTestContext
{
    /// <summary>Visible rectangles for the given text range. Backends may reject layouts
    /// outside their supported geometry subset instead of returning approximate bounds.</summary>
    IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length);
}
