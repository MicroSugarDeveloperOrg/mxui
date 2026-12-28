using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Shared styled glyph painting for optional drawing modules, including gradient text and presentation brushes.</summary>
public static class DrawingTextRendering
{
    public static void Draw(ITextLayoutContext context,TextLayout layout,Point origin,Brush brush,DrawingElement? owner=null)
        =>DrawingTextBrush.Draw(context,layout,origin,brush,owner);
}
