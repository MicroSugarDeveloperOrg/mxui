using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Template-owned preview painter, with no native resource or rendering-mode dependency.</summary>
public class DrawingColorPreviewPresenter : DrawingControl
{
    private Color? _color;
    private Brush? _brush;
    public DrawingColorPreviewPresenter() => IsHitTestVisible = false;
    protected override bool DrawOwnBackground => false;
    protected override void OnDraw(IDrawingContext context)
    {
        if (DrawingTree.GetTemplateOwner(this) is not DrawingColorPreviewer owner) return;
        var width = LayoutRect.Width; var height = LayoutRect.Height;
        if (width <= 0 || height <= 0) return;
        // Bound work even when a preview is stretched to cover a large viewport.
        var tile = Math.Max(owner.TileSize, Math.Max(width, height) / 128);
        if (owner.CheckerLight is { } light) DrawingBrushPainter.FillRectangle(context, new Rect(0, 0, width, height), light);
        if (owner.CheckerDark is { } dark)
            for (var row = 0; row * tile < height; row++)
                for (var column = (row + 1) % 2; column * tile < width; column += 2)
                    DrawingBrushPainter.FillRectangle(context, new Rect(column * tile, row * tile,
                        Math.Min(tile, width - column * tile), Math.Min(tile, height - row * tile)), dark);
        if (_color != owner.Color) { _color = owner.Color; _brush = new SolidColorBrush(owner.Color); }
        DrawingBrushPainter.FillRectangle(context, new Rect(0, 0, width, height), _brush!);
    }
}
