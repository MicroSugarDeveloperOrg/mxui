using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Paint template geometry through the public rendering contract, including non-solid brushes.</summary>
internal static class AntDesignBrushPainter
{
    public static void FillPath(IDrawingContext context, DrawingPath path, Rect bounds, Brush brush)
    {
        if (brush is SolidColorBrush solid) context.FillPath(path, solid.Color);
        else if (context is IBrushDrawingContext brushes) brushes.FillPath(path, bounds, brush);
    }
    public static void FillRoundedRectangle(IDrawingContext context, Rect bounds, CornerRadius radius, Brush brush)
        => FillPath(context, DrawingRoundedRectangle.GetPath(bounds, radius), bounds, brush);
}
