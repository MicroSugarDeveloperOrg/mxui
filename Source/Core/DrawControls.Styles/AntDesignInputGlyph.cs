using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;

public enum InputActionGlyph { Clear, Reveal, Increase, Decrease, Calendar, Clock }
/// <summary>Theme-owned vector clear/visibility icons; no editor behavior.</summary>
public sealed class AntDesignInputGlyph : DrawingControl
{
    public static readonly BindableProperty<AntDesignInputGlyph, InputActionGlyph> KindProperty = BindableProperty<AntDesignInputGlyph, InputActionGlyph>.Create(nameof(Kind), InputActionGlyph.Clear, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignInputGlyph, bool> IsRevealedProperty = BindableProperty<AntDesignInputGlyph, bool>.Create(nameof(IsRevealed), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignInputGlyph, Brush?> ForegroundProperty = BindableProperty<AntDesignInputGlyph, Brush?>.Create(nameof(Foreground), null, options: BindablePropertyOptions.AffectsRender);
    public InputActionGlyph Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public bool IsRevealed { get => GetValue(IsRevealedProperty); set => SetValue(IsRevealedProperty, value); }
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    protected override void OnDraw(IDrawingContext context)
    {
        if (Foreground is not SolidColorBrush brush) return;
        var w = LayoutRect.Width; var h = LayoutRect.Height; if (w <= 0 || h <= 0) return;
        if (Kind == InputActionGlyph.Clear)
        {
            context.FillEllipse(new Rect(w * .12, h * .12, w * .76, h * .76), brush.Color);
            context.DrawLine(new Point(w * .35, h * .35), new Point(w * .65, h * .65), Colors.White, 1);
            context.DrawLine(new Point(w * .65, h * .35), new Point(w * .35, h * .65), Colors.White, 1);
        }
        else if (Kind == InputActionGlyph.Calendar)
        {
            context.StrokePath(DrawingRoundedRectangle.GetPath(new Rect(w * .12, h * .2, w * .76, h * .68), new CornerRadius(1)), brush.Color, 1);
            context.DrawLine(new Point(w * .12, h * .4), new Point(w * .88, h * .4), brush.Color, 1);
            context.DrawLine(new Point(w * .32, h * .08), new Point(w * .32, h * .3), brush.Color, 1);
            context.DrawLine(new Point(w * .68, h * .08), new Point(w * .68, h * .3), brush.Color, 1);
        }
        else if (Kind == InputActionGlyph.Clock)
        {
            context.StrokePath(DrawingRoundedRectangle.GetPath(new Rect(w * .1, h * .1, w * .8, h * .8), new CornerRadius(Math.Min(w, h) * .4)), brush.Color, 1);
            context.DrawLine(new Point(w * .5, h * .25), new Point(w * .5, h * .52), brush.Color, 1);
            context.DrawLine(new Point(w * .5, h * .52), new Point(w * .7, h * .65), brush.Color, 1);
        }
        else if (Kind is InputActionGlyph.Increase or InputActionGlyph.Decrease)
        {
            var edge = Kind == InputActionGlyph.Increase ? .65 : .35;
            var tip = Kind == InputActionGlyph.Increase ? .3 : .7;
            context.DrawLine(new Point(w * .15, h * edge), new Point(w * .5, h * tip), brush.Color, 1);
            context.DrawLine(new Point(w * .5, h * tip), new Point(w * .85, h * edge), brush.Color, 1);
        }
        else
        {
            var outline = new DrawingPathBuilder().MoveTo(w * .08, h * .5)
                .CubicTo(w * .32, h * .12, w * .68, h * .12, w * .92, h * .5)
                .CubicTo(w * .68, h * .88, w * .32, h * .88, w * .08, h * .5).Close().Build();
            context.StrokePath(outline, brush.Color, 1);
            context.FillEllipse(new Rect(w * .4, h * .4, w * .2, h * .2), brush.Color);
            if (!IsRevealed) context.DrawLine(new Point(w * .15, h * .85), new Point(w * .85, h * .15), brush.Color, 1);
        }
    }
}
