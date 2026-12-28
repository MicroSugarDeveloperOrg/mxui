using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Preserves the solid ink fast path; capable backends mask the ordinary Brush painter with retained glyphs.</summary>
internal static class DrawingTextBrush
{
    internal static Color SolidColor(Brush brush) => DrawingBrushPainter.FallbackColor(brush);

    internal static void Draw(ITextLayoutContext context, TextLayout layout, Point origin, Brush brush, DrawingElement? owner=null)
    {
        brush=owner?.ResolveBrushPresentation(brush)??brush;
        if(brush is SolidColorBrush solid)
        { if(solid.Color.A!=0)context.DrawTextLayout(layout,origin,solid.Color); return; }
        var size=layout.Metrics.Size; if(size.Width<=0||size.Height<=0)return;
        if(context is ITextMaskDrawingContext masks)
        {
            var bounds=new Rect(origin.X,origin.Y,size.Width,size.Height);
            using(var mask=masks.PushTextMask(layout,origin,bounds))
                DrawingBrushPainter.FillRectangle(mask.Context,bounds,brush);
            if(layout is AdvancedTextLayout advanced&&context is IMultilineTextGeometryContext composed)advanced.DrawExplicitInk(composed,origin,SolidColor(brush));
            return;
        }
        var color=SolidColor(brush); if(color.A!=0)context.DrawTextLayout(layout,origin,color);
    }
}
