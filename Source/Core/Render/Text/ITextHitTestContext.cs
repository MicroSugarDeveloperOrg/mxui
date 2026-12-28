namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional text-layout geometry from the same backend that shapes and draws the text.
/// A backend may reject layouts outside its supported geometry subset rather than return
/// approximate positions. Multiline support
/// with visual-side affinity is advertised separately by IMultilineTextGeometryContext.</summary>
public interface ITextHitTestContext : ITextLayoutContext
{
    /// <summary>One-pixel caret rectangle in layout-local logical coordinates at a UTF-16 boundary.</summary>
    Rect GetCaretBounds(TextLayout layout, int textPosition);
    /// <summary>Closest UTF-16 text-element boundary to a layout-local point.</summary>
    int HitTestTextPosition(TextLayout layout, Point point);
}
