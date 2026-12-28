using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Optional themed connector ink; its rectangle and direction are supplied by the generic layout.</summary>
public sealed class AntDesignStepsConnector : DrawingControl
{
    public static readonly BindableProperty<AntDesignStepsConnector, StepsType> TypeProperty = BindableProperty<AntDesignStepsConnector, StepsType>.Create(nameof(Type), StepsType.Default, options: BindablePropertyOptions.AffectsRender);
    public StepsType Type { get => GetValue(TypeProperty); set => SetValue(TypeProperty, value); }
    protected override bool DrawOwnBackground => false;
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context);
        if (LayoutRect.Width <= 0 || LayoutRect.Height <= 0 || Background is not SolidColorBrush brush) return;
        if (Type != StepsType.Navigation) { context.FillRectangle(new Rect(0, 0, LayoutRect.Width, LayoutRect.Height), brush.Color); return; }
        var x = LayoutRect.Width / 2; var y = LayoutRect.Height / 2; var offset = DrawingFlowLayout.IsRightToLeft(this) ? -3d : 3d;
        context.StrokePath(new DrawingPathBuilder().MoveTo(x - offset, y - 5).LineTo(x + offset, y).LineTo(x - offset, y + 5).Build(), brush.Color, 1);
    }
}
