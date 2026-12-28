using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Gradient waiting placeholder and actual application progress. Motion never changes Percent.</summary>
public sealed class AntDesignImageProgressVisual : AntDesignLoadingVisual
{
    public static readonly BindableProperty<AntDesignImageProgressVisual, double?> PercentProperty = BindableProperty<AntDesignImageProgressVisual, double?>.Create(nameof(Percent), null,
        validateValue: static (_, v) => v is null || !double.IsNaN(v.Value) && !double.IsInfinity(v.Value) && v >= 0 && v <= 100, options: BindablePropertyOptions.AffectsRender);
    public double? Percent { get => GetValue(PercentProperty); set => SetValue(PercentProperty, value); }
    public static readonly BindableProperty<AntDesignImageProgressVisual, Brush?> ForegroundProperty = BindableProperty<AntDesignImageProgressVisual, Brush?>.Create(nameof(Foreground), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    private readonly LinearGradientBrush?[] _gradients = new LinearGradientBrush?[64];
    protected override bool CanAnimate => Percent is null;
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == PercentProperty) SynchronizeMotion(); if (property == BackgroundProperty) Array.Clear(_gradients, 0, _gradients.Length); }
    protected override Size MeasureOverride(Size constraint) => new(Math.Min(96, constraint.Width), Math.Min(96, constraint.Height));
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context);
        var box = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height); if (box.Width <= 0 || box.Height <= 0) return;
        var fill = (Background as SolidColorBrush)?.Color ?? Color.FromHtml("#f0f0f0");
        var path = DrawingRoundedRectangle.GetPath(box, CornerRadius);
        if (Percent is null && IsAnimating && context is IBrushDrawingContext brushes)
        {
            var index = Math.Min(63, (int)(Phase * 64));
            var gradient = _gradients[index] ??= new LinearGradientBrush(new Point(index / 63d * 2 - 1, .5), new Point(index / 63d * 2 + .5, .5),
                new GradientStop(0, fill), new GradientStop(.5, Color.FromArgb((byte)(fill.A / 2), fill.R, fill.G, fill.B)), new GradientStop(1, fill));
            brushes.FillPath(path, box, gradient);
        }
        else context.FillPath(path, fill);
        if (Percent is double percent && Foreground is SolidColorBrush ink)
        {
            var width = Math.Min(120, Math.Max(0, box.Width - 32)); var track = new Rect((box.Width - width) / 2, box.Height * .65, width, 4);
            context.FillPath(DrawingRoundedRectangle.GetPath(track, new CornerRadius(2)), Color.FromArgb(40, ink.Color.R, ink.Color.G, ink.Color.B));
            if (percent > 0) context.FillPath(DrawingRoundedRectangle.GetPath(new Rect(track.X, track.Y, width * percent / 100, 4), new CornerRadius(2)), ink.Color);
        }
    }
}
