using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Font-independent scrollbar chevron. Appearance comes from the arrow button's Foreground.</summary>
public class DrawingScrollBarArrowPresenter : DrawingControl
{
    public static readonly BindableProperty<DrawingScrollBarArrowPresenter, bool> IsDecreaseProperty =
        BindableProperty<DrawingScrollBarArrowPresenter, bool>.Create(nameof(IsDecrease), false, options: BindablePropertyOptions.AffectsRender);
    public bool IsDecrease { get => GetValue(IsDecreaseProperty); set => SetValue(IsDecreaseProperty, value); }
    public DrawingScrollBarArrowPresenter() => IsHitTestVisible = false;
    protected override bool DrawOwnBackground => false;
    protected override void OnDraw(IDrawingContext context)
    {
        var button = DrawingTree.GetTemplateOwner(this) as DrawingRepeatButton;
        if (button?.Foreground is not Brush brush) return;
        DrawingScrollBar? bar = null;
        for (var parent = button.VisualParent; parent is not null; parent = parent.VisualParent)
            if (parent is DrawingScrollBar found) { bar = found; break; }
        var x = LayoutRect.Width / 2; var y = LayoutRect.Height / 2;
        var radius = Math.Min(3, Math.Min(LayoutRect.Width, LayoutRect.Height) / 4);
        var direction = IsDecrease ? -1 : 1;
        var vertical = bar?.Orientation == Orientation.Vertical;
        var tip = vertical ? new Point(x, y + direction * radius / 2) : new Point(x + direction * radius / 2, y);
        var first = vertical ? new Point(x - radius, y - direction * radius / 2) : new Point(x - direction * radius / 2, y - radius);
        var last = vertical ? new Point(x + radius, y - direction * radius / 2) : new Point(x - direction * radius / 2, y + radius);
        var color = DrawingBrushPainter.FallbackColor(brush);
        context.DrawLine(first, tip, color, 1.25); context.DrawLine(tip, last, color, 1.25);
    }
}
