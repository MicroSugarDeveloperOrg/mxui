using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public class DrawingRectangle : DrawingShape, IDrawingRectangle
{
    static DrawingRectangle() => StretchProperty.OverrideMetadata<DrawingRectangle, ImageStretch>(ImageStretch.Fill);
    public static readonly BindableProperty<DrawingRectangle, double> RadiusXProperty =
        BindableProperty<DrawingRectangle, double>.Create(nameof(RadiusX), 0, validateValue: static (_, v) => Finite(v) && v >= 0, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingRectangle, double> RadiusYProperty =
        BindableProperty<DrawingRectangle, double>.Create(nameof(RadiusY), 0, validateValue: static (_, v) => Finite(v) && v >= 0, options: BindablePropertyOptions.AffectsMeasure);
    public double RadiusX { get => GetValue(RadiusXProperty); set => SetValue(RadiusXProperty, value); }
    public double RadiusY { get => GetValue(RadiusYProperty); set => SetValue(RadiusYProperty, value); }
    protected override bool UsesLayoutSize => true;
    protected override DrawingGeometry? CreateGeometry(Size size)
    {
        var inset = Stroke is not null ? StrokeThickness / 2 : 0;
        var width = size.Width - 2 * inset; var height = size.Height - 2 * inset;
        if (width <= 0 || height <= 0) return null;
        var bounds = new Rect(inset, inset, width, height);
        var x = Math.Min(RadiusX, width / 2); var y = Math.Min(RadiusY, height / 2);
        if (x == 0 || y == 0) return DrawingGeometry.Rectangle(bounds, CornerRadius);
        const double k = 0.5522847498307936;
        var l = bounds.Left; var t = bounds.Top; var r = bounds.Right; var b = bounds.Bottom;
        return new(new DrawingPathBuilder().MoveTo(l + x, t).LineTo(r - x, t)
            .CubicTo(r - x + x * k, t, r, t + y - y * k, r, t + y).LineTo(r, b - y)
            .CubicTo(r, b - y + y * k, r - x + x * k, b, r - x, b).LineTo(l + x, b)
            .CubicTo(l + x - x * k, b, l, b - y + y * k, l, b - y).LineTo(l, t + y)
            .CubicTo(l, t + y - y * k, l + x - x * k, t, l + x, t).Close().Build());
    }
}

public class DrawingEllipse : DrawingShape, IDrawingEllipse
{
    static DrawingEllipse() => StretchProperty.OverrideMetadata<DrawingEllipse, ImageStretch>(ImageStretch.Fill);
    protected override bool UsesLayoutSize => true;
    protected override DrawingGeometry? CreateGeometry(Size size)
    {
        var inset = Stroke is not null ? StrokeThickness / 2 : 0;
        return size.Width > 2 * inset && size.Height > 2 * inset
            ? DrawingGeometry.Ellipse(new Rect(inset, inset, size.Width - 2 * inset, size.Height - 2 * inset)) : null;
    }
}

public class DrawingLine : DrawingShape, IDrawingLine
{
    public static readonly BindableProperty<DrawingLine, Point> StartPointProperty =
        BindableProperty<DrawingLine, Point>.Create(nameof(StartPoint), default,
            validateValue: static (_, v) => Finite(v.X) && Finite(v.Y), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingLine, Point> EndPointProperty =
        BindableProperty<DrawingLine, Point>.Create(nameof(EndPoint), default,
            validateValue: static (_, v) => Finite(v.X) && Finite(v.Y), options: BindablePropertyOptions.AffectsMeasure);
    public Point StartPoint { get => GetValue(StartPointProperty); set => SetValue(StartPointProperty, value); }
    public Point EndPoint { get => GetValue(EndPointProperty); set => SetValue(EndPointProperty, value); }
    protected override DrawingGeometry CreateGeometry(Size size)
        => new(new DrawingPathBuilder().MoveTo(StartPoint.X, StartPoint.Y).LineTo(EndPoint.X, EndPoint.Y).Build());
}

public class DrawingPolyline : DrawingShape, IDrawingPolyline
{
    public static readonly BindableProperty<DrawingPolyline, DrawingPoints> PointsProperty =
        BindableProperty<DrawingPolyline, DrawingPoints>.Create(nameof(Points), DrawingPoints.Empty,
            validateValue: static (_, v) => v is not null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingPolyline, DrawingFillRule> FillRuleProperty =
        BindableProperty<DrawingPolyline, DrawingFillRule>.Create(nameof(FillRule), DrawingFillRule.EvenOdd,
            validateValue: static (_, v) => v is DrawingFillRule.NonZero or DrawingFillRule.EvenOdd, options: BindablePropertyOptions.AffectsMeasure);
    public DrawingPoints Points { get => GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    IReadOnlyList<Point> IDrawingPolyline.Points
    { get => Points.Values; set => Points = new DrawingPoints((value ?? throw new ArgumentNullException(nameof(value))).ToArray()); }
    public DrawingFillRule FillRule { get => GetValue(FillRuleProperty); set => SetValue(FillRuleProperty, value); }
    protected virtual bool IsClosed => false;
    protected override DrawingGeometry? CreateGeometry(Size size)
    {
        if (Points.Values.Count == 0) return null;
        var builder = new DrawingPathBuilder().MoveTo(Points.Values[0].X, Points.Values[0].Y);
        for (var i = 1; i < Points.Values.Count; i++) builder.LineTo(Points.Values[i].X, Points.Values[i].Y);
        if (IsClosed) builder.Close();
        return new(builder.Build(), FillRule);
    }
}

public class DrawingPolygon : DrawingPolyline, IDrawingPolygon { protected override bool IsClosed => true; }
