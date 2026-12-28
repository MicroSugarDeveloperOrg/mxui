using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Immediate-mode, source-over solid-color drawing in logical pixels, origin at top-left.
/// Valid only during its drawing session on the host UI thread; never retain it between frames.
/// Shapes are clipped to the surface and the native dirty region. The surface clip is the view's
/// draw area — the layout frame Core computed, which is exactly what <see cref="IView.ClipToBounds"/>
/// means when it is <c>true</c>; backends must apply that same rectangle as the first clip, so the
/// self-drawn half and the native-control half can never disagree about where drawing is bounded.
/// Empty rectangles are no-ops.
/// Coordinates must be finite; negative rectangle sizes and non-positive line widths are invalid.
/// Derived rectangle edges must also be finite. Backends may reject values outside their native numeric range.
/// This minimal contract does not promise identical antialiasing across backends.</summary>
public interface IDrawingContext
{
    IDrawingState Save();
    /// <summary>Concatenate current * transform (column-vector convention). Singular transforms are rejected.</summary>
    void ConcatTransform(DrawingTransform transform);
    /// <summary>Intersect with a rectangle under the current transform. Later transforms do not move this clip.
    /// Empty rectangles clip all drawing. Save/restore cannot remove the host's original clip.</summary>
    void ClipRectangle(Rect bounds);
    /// <summary>Fill closes open figures implicitly, without changing the reusable path.</summary>
    void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero);
    /// <summary>Solid centered stroke, flat caps and round joins. Open figures remain open.</summary>
    void StrokePath(IDrawingPath path, Color color, double width = 1);
    void FillRectangle(Rect bounds, Color color);
    void FillEllipse(Rect bounds, Color color);
    /// <summary>Centered solid stroke with flat end caps; width is in logical pixels.</summary>
    void DrawLine(Point start, Point end, Color color, double width = 1);
}
