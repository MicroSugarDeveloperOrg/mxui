using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional immutable geometry clip for an element and its entire visual subtree.
/// Coordinates are element-local DIP, transformed with the element, not stretched with layout.
/// Null disables geometry clipping; an empty geometry suppresses drawing and point input.</summary>
public interface IDrawingGeometryClip
{
    IDrawingGeometry? Clip { get; set; }
    /// <summary>Test the local filled clip, including its fill rule. Null means unrestricted.</summary>
    bool ContainsClipPoint(Point localPoint);
}
