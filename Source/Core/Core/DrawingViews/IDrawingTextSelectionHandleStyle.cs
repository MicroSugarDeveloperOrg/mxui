using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional selection handle styling in logical pixels. A null brush hides
/// handles without disabling text selection or clipboard actions.</summary>
public interface IDrawingTextSelectionHandleStyle : IDrawingTextSelectionInteraction
{
    Brush? SelectionHandleBrush { get; set; }
    double SelectionHandleSize { get; set; }
    Thickness SelectionHandleHitTestPadding { get; set; }
}
