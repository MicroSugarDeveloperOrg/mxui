using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;
public sealed class AntDesignCollapseIcon : DrawingControl
{
    public static readonly BindableProperty<AntDesignCollapseIcon, Brush?> StrokeBrushProperty = BindableProperty<AntDesignCollapseIcon, Brush?>.Create(nameof(StrokeBrush), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? StrokeBrush { get => GetValue(StrokeBrushProperty); set => SetValue(StrokeBrushProperty, value); }
    public static readonly BindableProperty<AntDesignCollapseIcon, double> AngleProperty = BindableProperty<AntDesignCollapseIcon, double>.Create(nameof(Angle), 0d, options: BindablePropertyOptions.AffectsRender);
    public double Angle { get => GetValue(AngleProperty); set => SetValue(AngleProperty, value); }
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context); if (StrokeBrush is not SolidColorBrush brush) return;
        var radians = Angle * Math.PI / 180; var direction = DrawingFlowLayout.IsRightToLeft(this) ? -1 : 1;
        Point Rotate(double x, double y) => new(LayoutRect.Width / 2 + direction * (x * Math.Cos(radians) - y * Math.Sin(radians)), LayoutRect.Height / 2 + x * Math.Sin(radians) + y * Math.Cos(radians));
        context.DrawLine(Rotate(-2, -4), Rotate(2, 0), brush.Color, 1.5); context.DrawLine(Rotate(2, 0), Rotate(-2, 4), brush.Color, 1.5);
    }
}
