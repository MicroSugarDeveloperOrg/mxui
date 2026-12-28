using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Four fading, rotating dots, or a determinate circular progress indicator.</summary>
public sealed class AntDesignSpinIndicator : AntDesignLoadingVisual
{
    public static readonly BindableProperty<AntDesignSpinIndicator, SpinSize> SizeProperty = BindableProperty<AntDesignSpinIndicator, SpinSize>.Create(nameof(Size), SpinSize.Medium,
        validateValue: static (_, v) => v >= SpinSize.Small && v <= SpinSize.Large, options: BindablePropertyOptions.AffectsMeasure);
    public SpinSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public static readonly BindableProperty<AntDesignSpinIndicator, Brush?> ForegroundProperty = BindableProperty<AntDesignSpinIndicator, Brush?>.Create(nameof(Foreground), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public static readonly BindableProperty<AntDesignSpinIndicator, double?> PercentProperty = BindableProperty<AntDesignSpinIndicator, double?>.Create(nameof(Percent), null,
        validateValue: static (_, v) => v is null || !double.IsNaN(v.Value) && !double.IsInfinity(v.Value) && v >= 0 && v <= 100, options: BindablePropertyOptions.AffectsRender);
    public double? Percent { get => GetValue(PercentProperty); set => SetValue(PercentProperty, value); }
    public static readonly BindableProperty<AntDesignSpinIndicator, bool> IsIndeterminateProperty = BindableProperty<AntDesignSpinIndicator, bool>.Create(nameof(IsIndeterminate), false, options: BindablePropertyOptions.AffectsRender);
    public bool IsIndeterminate { get => GetValue(IsIndeterminateProperty); set => SetValue(IsIndeterminateProperty, value); }
    protected override bool CanAnimate => Percent is null;
    protected override double Period => 1.2;
    protected override Type? LayoutInkBoundsOwner => typeof(AntDesignSpinIndicator);
    protected override Size MeasureOverride(Size constraint)
    { var d = Size == SpinSize.Small ? 14d : Size == SpinSize.Large ? 32d : 20d; return new Size(Math.Min(constraint.Width, d), Math.Min(constraint.Height, d)); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == PercentProperty) SynchronizeMotion(); }
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context);
        if (Foreground is not SolidColorBrush foreground) return;
        var d = Math.Min(LayoutRect.Width, LayoutRect.Height); if (d <= 0) return;
        var cx = LayoutRect.Width / 2; var cy = LayoutRect.Height / 2;
        if (Percent is not null || IsIndeterminate)
        {
            var stroke = Math.Max(1.5, d / 10); var radius = Math.Max(0, (d - stroke) / 2);
            var start = -Math.PI / 2 + (Percent is null && IsAnimating ? Phase * Math.PI * 2 : 0);
            var fraction = Percent is double percent ? percent / 100 : IsAnimating ? .15 + .65 * (.5 - .5 * Math.Cos(Phase * Math.PI * 2)) : .65;
            context.StrokePath(new DrawingPathBuilder().AddEllipse(new Rect(cx - radius, cy - radius, radius * 2, radius * 2)).Build(), Alpha(foreground.Color, .15), stroke);
            if (fraction > 0 && radius > 0)
            {
                var sweep = Math.PI * 2 * fraction;
                context.StrokePath(new DrawingPathBuilder().MoveTo(cx + radius * Math.Cos(start), cy + radius * Math.Sin(start)).ArcTo(cx, cy, radius, start, sweep).Build(), foreground.Color, stroke);
                foreach (var angle in new[] { start, start + sweep })
                    context.FillEllipse(new Rect(cx + radius * Math.Cos(angle) - stroke / 2, cy + radius * Math.Sin(angle) - stroke / 2, stroke, stroke), foreground.Color);
            }
            return;
        }
        var dot = d * .3; var radiusDot = (d - dot) / 2;
        for (var i = 0; i < 4; i++)
        {
            var angle = ((IsAnimating ? Phase * 360 : 45) + i * 90) * Math.PI / 180;
            var opacity = IsAnimating ? .25 + .75 * ((Phase * 2 + i / 4d) % 1) : .3 + .7 * i / 3;
            context.FillEllipse(new Rect(cx + radiusDot * Math.Cos(angle) - dot / 2, cy + radiusDot * Math.Sin(angle) - dot / 2, dot, dot), Alpha(foreground.Color, opacity));
        }
    }
    private static Color Alpha(Color color, double alpha) => Color.FromArgb((byte)Math.Round(color.A * alpha), color.R, color.G, color.B);
}
