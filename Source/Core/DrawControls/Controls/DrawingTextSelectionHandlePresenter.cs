using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Default circular handle. Override Draw for alternative shapes; no visual tree, subscriptions or native resources.</summary>
public class DrawingTextSelectionHandlePresenter : IDrawingTextSelectionHandlePresenter
{
    public static IDrawingTextSelectionHandlePresenter Default { get; } = new DrawingTextSelectionHandlePresenter();
    public virtual void Draw(IDrawingContext context, IDrawingTextSelectionHandleFrame frame)
    {
        if (frame.IsActive) DrawingBrushPainter.FillEllipse(context, frame.Bounds, frame.Brush);
    }
}
