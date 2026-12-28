using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.Rendering;

/// <summary>Draw inherited glyph coverage without replacing explicitly colored rich runs
/// or custom inline content. Ordinary retained native shaping is reused.</summary>
public static class DrawingTextCoverage
{
    public static void Draw(ITextLayoutContext context,TextLayout layout,Point origin)
    {
        if(layout is AdvancedTextLayout advanced&&context is IMultilineTextGeometryContext composed)advanced.DrawInheritedInk(composed,origin);
        else context.DrawTextLayout(layout,origin,Colors.White);
    }
}
