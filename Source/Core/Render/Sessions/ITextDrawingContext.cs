using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Optional single-line text capability. The origin is the top-left of the native text layout box,
/// in logical pixels. Text is rendered with the current transform, clip and source-over composition.
/// FontDescriptor selects application defaults or explicit installed/embedded candidates.
/// Paragraph layout, wrapping, trimming and reusable native layouts belong to ITextLayoutContext.
/// </summary>
public interface ITextDrawingContext : IDrawingContext
{
    void DrawText(string text, Point origin, Color color, FontDescriptor? style = null);
}
