using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Handler-free, read-only text. Intrinsic metrics come from the drawing backend.</summary>
public interface IDrawingTextBlock : IDrawingControl
{
    string? Text { get; set; }
    Brush? Foreground { get; set; }
    FontDescriptor TextStyle { get; set; }
    TextLayoutWrapping Wrapping { get; set; }
    TextLayoutAlignment TextAlignment { get; set; }
    TextLayoutTrimming Trimming { get; set; }
    TextLayoutDirection Direction { get; set; }
    int? MaxLines { get; set; }
    double? LineHeight { get; set; }
    string? Language { get; set; }
}
