using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional spectrum painter. Marker appearance comes from the theme. The color plane is
/// defined by the HSV input domain; replacing this part replaces its presentation entirely.
/// HSV composes from three layers: the hue (a gradient along its axis, or solid when fixed), a white veil of
/// 1 - saturation and a black veil of 1 - value, each a ramp along its axis or uniform when fixed.</summary>
public class DrawingColorSpectrumPresenter : DrawingControl
{
    public static readonly BindableProperty<DrawingColorSpectrumPresenter, Brush?> MarkerBrushProperty =
        BindableProperty<DrawingColorSpectrumPresenter, Brush?>.Create(nameof(MarkerBrush), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorSpectrumPresenter, double> MarkerDiameterProperty =
        BindableProperty<DrawingColorSpectrumPresenter, double>.Create(nameof(MarkerDiameter), 10d,
            validateValue: static (_, v) => DrawingRangeBase.Positive(v), options: BindablePropertyOptions.AffectsRender);
    public Brush? MarkerBrush { get => GetValue(MarkerBrushProperty); set => SetValue(MarkerBrushProperty, value); }
    public double MarkerDiameter { get => GetValue(MarkerDiameterProperty); set => SetValue(MarkerDiameterProperty, value); }
    private const int RingSegments = 90;
    private string? _cacheKey;
    private Brush[]? _layers;
    public DrawingColorSpectrumPresenter() => IsHitTestVisible = false;
    protected override bool DrawOwnBackground => false;
    protected override void OnDraw(IDrawingContext context)
    {
        if (DrawingTree.GetTemplateOwner(this) is not DrawingColorSpectrum owner) return;
        var bounds = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var (first, second) = DrawingColorSpectrum.Axes(owner.Components);
        Point marker;
        if (owner.IsRing)
        {
            var radius = Math.Min(bounds.Width, bounds.Height) / 2;
            var center = new Point(bounds.Width / 2, bounds.Height / 2);
            DrawRing(context, owner, second, center, radius);
            var angle = (owner.Range(HsvComponent.Hue).Minimum + owner.Position(HsvComponent.Hue) * Span(owner, HsvComponent.Hue)) * Math.PI / 180;
            var distance = owner.Position(second) * radius;
            marker = new Point(center.X + Math.Cos(angle) * distance, center.Y - Math.Sin(angle) * distance);
        }
        else
        {
            foreach (var layer in BoxLayers(owner, first, second)) DrawingBrushPainter.FillRectangle(context, bounds, layer);
            marker = new Point(owner.Position(first) * bounds.Width, (1 - owner.Position(second)) * bounds.Height);
        }
        if (MarkerBrush is null) return;
        var diameter = Math.Min(MarkerDiameter, Math.Min(bounds.Width, bounds.Height));
        var x = Math.Max(0, Math.Min(bounds.Width - diameter, marker.X - diameter / 2));
        var y = Math.Max(0, Math.Min(bounds.Height - diameter, marker.Y - diameter / 2));
        var dot = new Rect(x, y, diameter, diameter);
        DrawingBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(dot).Build(), dot, MarkerBrush);
    }

    private static double Span(DrawingColorSpectrum owner, HsvComponent component)
    { var (min, max) = owner.Range(component); return max - min; }

    // Layers depend only on the plotted pair, the ranges and the fixed third component; rebuild when those change.
    private Brush[] BoxLayers(DrawingColorSpectrum owner, HsvComponent first, HsvComponent second)
    {
        var third = owner.ThirdComponent;
        var key = string.Join("|", owner.Components, owner.MinHue, owner.MaxHue, owner.MinSaturation, owner.MaxSaturation,
            owner.MinValue, owner.MaxValue, Math.Round(owner.Get(third), 4));
        if (_layers is not null && key == _cacheKey) return _layers;
        Brush Ramp(HsvComponent axis, Func<double, Color> color)
        {
            var (min, max) = owner.Range(axis);
            var horizontal = axis == first;
            var steps = axis == HsvComponent.Hue ? 12 : 1;
            var stops = new GradientStop[steps + 1];
            for (var i = 0; i <= steps; i++)
            {
                var t = i / (double)steps;
                // Y grows downward while the second component grows upward.
                stops[i] = new GradientStop(horizontal ? t : 1 - t, color(min + t * (max - min)));
            }
            return new LinearGradientBrush(new Point(0, 0), horizontal ? new Point(1, 0) : new Point(0, 1), stops);
        }
        Brush Layer(HsvComponent component, Func<double, Color> color) =>
            component == first || component == second ? Ramp(component, color) : new SolidColorBrush(color(owner.Get(component)));
        _layers = new[]
        {
            Layer(HsvComponent.Hue, h => Color.FromHsv(h, 1, 1)),
            Layer(HsvComponent.Saturation, s => Color.FromArgb((byte)Math.Round((1 - s) * 255), 255, 255, 255)),
            Layer(HsvComponent.Value, v => Color.FromArgb((byte)Math.Round((1 - v) * 255), 0, 0, 0)),
        };
        _cacheKey = key;
        return _layers;
    }

    // Hue around the ring as solid wedges; the radial component and the fixed third as veils over the disc.
    private static void DrawRing(IDrawingContext context, DrawingColorSpectrum owner, HsvComponent radial, Point center, double radius)
    {
        if (radius <= 0) return;
        var disc = new Rect(center.X - radius, center.Y - radius, radius * 2, radius * 2);
        var (hueMin, hueMax) = owner.Range(HsvComponent.Hue);
        for (var i = 0; i < RingSegments; i++)
        {
            var a0 = (hueMin + (hueMax - hueMin) * i / RingSegments) * Math.PI / 180;
            var a1 = (hueMin + (hueMax - hueMin) * (i + 1.02) / RingSegments) * Math.PI / 180;
            var path = new DrawingPathBuilder().MoveTo(center.X, center.Y)
                .LineTo(center.X + Math.Cos(a0) * radius, center.Y - Math.Sin(a0) * radius)
                .LineTo(center.X + Math.Cos(a1) * radius, center.Y - Math.Sin(a1) * radius).Close().Build();
            var hue = hueMin + (hueMax - hueMin) * (i + .5) / RingSegments;
            DrawingBrushPainter.FillPath(context, path, disc, new SolidColorBrush(Color.FromHsv(hue, 1, 1)));
        }
        var circle = new DrawingPathBuilder().AddEllipse(disc).Build();
        var (min, max) = owner.Range(radial);
        Color Veil(HsvComponent component, double amount) => component == HsvComponent.Saturation
            ? Color.FromArgb((byte)Math.Round((1 - amount) * 255), 255, 255, 255) : Color.FromArgb((byte)Math.Round((1 - amount) * 255), 0, 0, 0);
        DrawingBrushPainter.FillPath(context, circle, disc, new RadialGradientBrush(new Point(.5, .5), .5, .5,
            new GradientStop(0, Veil(radial, min)), new GradientStop(1, Veil(radial, max))));
        var fixedComponent = radial == HsvComponent.Saturation ? HsvComponent.Value : HsvComponent.Saturation;
        DrawingBrushPainter.FillPath(context, circle, disc, new SolidColorBrush(Veil(fixedComponent, owner.Get(fixedComponent))));
    }
}
