using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Third-party appearance extension: input, clipping and selection stay with the text control.</summary>
public sealed class RenderSampleSelectionHandlePresenter : DrawingTextSelectionHandlePresenter
{
    public override void Draw(IDrawingContext context, IDrawingTextSelectionHandleFrame frame)
    {
        if (!frame.IsActive) return;
        var bounds = frame.Bounds; var brush = frame.Brush;
        if (brush is SolidColorBrush solid) context.FillRectangle(bounds, solid.Color);
        else
        {
            if (brush is LinearGradientBrush or RadialGradientBrush && context is IBrushDrawingContext brushes)
                try { brushes.FillRectangle(bounds, brush); return; } catch (NotSupportedException) { }
            base.Draw(context, frame);
        }
    }
}
