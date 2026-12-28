using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Standard XAML Arc: an elliptical arc inscribed in the shape bounds, from StartAngle sweeping SweepAngle
/// degrees (0 = right, clockwise). Usually stroked.</summary>
public class DrawingArc : DrawingShape
{
    public static readonly BindableProperty<DrawingArc, double> StartAngleProperty =
        BindableProperty<DrawingArc, double>.Create(nameof(StartAngle), 0d, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingArc, double> SweepAngleProperty =
        BindableProperty<DrawingArc, double>.Create(nameof(SweepAngle), 0d, options: BindablePropertyOptions.AffectsRender);
    public double StartAngle { get => GetValue(StartAngleProperty); set => SetValue(StartAngleProperty, value); }
    public double SweepAngle { get => GetValue(SweepAngleProperty); set => SetValue(SweepAngleProperty, value); }
    protected override bool UsesLayoutSize => true;
    protected override bool AffectsSourceGeometry(BindableProperty property) =>
        property == StartAngleProperty || property == SweepAngleProperty || base.AffectsSourceGeometry(property);
    protected override DrawingGeometry? CreateGeometry(Size size) => ArcGeometry.Create(size, StrokeThickness, StartAngle, SweepAngle, sector: false);
}

/// <summary>Standard XAML Sector: a filled pie slice inscribed in the shape bounds.</summary>
public class DrawingSector : DrawingShape
{
    public static readonly BindableProperty<DrawingSector, double> StartAngleProperty =
        BindableProperty<DrawingSector, double>.Create(nameof(StartAngle), 0d, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingSector, double> SweepAngleProperty =
        BindableProperty<DrawingSector, double>.Create(nameof(SweepAngle), 0d, options: BindablePropertyOptions.AffectsRender);
    public double StartAngle { get => GetValue(StartAngleProperty); set => SetValue(StartAngleProperty, value); }
    public double SweepAngle { get => GetValue(SweepAngleProperty); set => SetValue(SweepAngleProperty, value); }
    protected override bool UsesLayoutSize => true;
    protected override bool AffectsSourceGeometry(BindableProperty property) =>
        property == StartAngleProperty || property == SweepAngleProperty || base.AffectsSourceGeometry(property);
    protected override DrawingGeometry? CreateGeometry(Size size) => ArcGeometry.Create(size, StrokeThickness, StartAngle, SweepAngle, sector: true);
}

internal static class ArcGeometry
{
    /// <summary>Arc (or pie slice) on the ellipse inscribed in the size, inset by half the stroke for arcs.
    /// Built from cubic segments of at most 90 degrees each.</summary>
    internal static DrawingGeometry? Create(Size size, double strokeThickness, double start, double sweep, bool sector)
    {
        var inset = sector ? 0 : strokeThickness / 2;
        var width = size.Width - inset * 2; var height = size.Height - inset * 2;
        if (!(width > 0) || !(height > 0) || sweep == 0 || double.IsNaN(start) || double.IsInfinity(start) || double.IsNaN(sweep) || double.IsInfinity(sweep)) return null;
        sweep = Math.Max(-360, Math.Min(360, sweep));
        var cx = inset + width / 2; var cy = inset + height / 2; var rx = width / 2; var ry = height / 2;
        var builder = new DrawingPathBuilder();
        Point At(double degrees) { var r = degrees * Math.PI / 180; return new Point(cx + rx * Math.Cos(r), cy + ry * Math.Sin(r)); }
        var first = At(start);
        if (sector) { builder.MoveTo(cx, cy); builder.LineTo(first.X, first.Y); }
        else builder.MoveTo(first.X, first.Y);
        var segments = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / 90));
        var step = sweep / segments;
        for (var i = 0; i < segments; i++)
        {
            var a0 = (start + step * i) * Math.PI / 180; var a1 = (start + step * (i + 1)) * Math.PI / 180;
            var k = 4.0 / 3.0 * Math.Tan((a1 - a0) / 4);
            var c1 = new Point(cx + rx * (Math.Cos(a0) - k * Math.Sin(a0)), cy + ry * (Math.Sin(a0) + k * Math.Cos(a0)));
            var c2 = new Point(cx + rx * (Math.Cos(a1) + k * Math.Sin(a1)), cy + ry * (Math.Sin(a1) - k * Math.Cos(a1)));
            var end = new Point(cx + rx * Math.Cos(a1), cy + ry * Math.Sin(a1));
            builder.CubicTo(c1.X, c1.Y, c2.X, c2.Y, end.X, end.Y);
        }
        if (sector) builder.Close();
        return new DrawingGeometry(builder.Build());
    }
}
