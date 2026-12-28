using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Handler-free vector leaf. Drawing, layout and precise hit testing share one retained path.
/// Stretch scales geometry; stroke thickness remains in logical pixels.</summary>
[DrawingPseudoClasses("pointerover", "pressed")]
public abstract class DrawingShape : DrawingControl, IDrawingShape
{
    protected DrawingShape() => ClipToBounds = false;
    public static readonly BindableProperty<DrawingShape, Brush?> FillProperty =
        BindableProperty<DrawingShape, Brush?>.Create(nameof(Fill), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingShape, Brush?> StrokeProperty =
        BindableProperty<DrawingShape, Brush?>.Create(nameof(Stroke), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingShape, double> StrokeThicknessProperty =
        BindableProperty<DrawingShape, double>.Create(nameof(StrokeThickness), 1,
            validateValue: static (_, value) => Finite(value) && value >= 0, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingShape, ImageStretch> StretchProperty =
        BindableProperty<DrawingShape, ImageStretch>.Create(nameof(Stretch), ImageStretch.None,
            validateValue: static (_, value) => value is ImageStretch.None or ImageStretch.Fill or ImageStretch.Uniform or ImageStretch.UniformToFill,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingShape, DrawingLineCap> StrokeLineCapProperty =
        BindableProperty<DrawingShape, DrawingLineCap>.Create(nameof(StrokeLineCap), DrawingLineCap.Flat,
            validateValue: static (_, value) => value is DrawingLineCap.Flat or DrawingLineCap.Round or DrawingLineCap.Square,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingShape, DrawingLineJoin> StrokeLineJoinProperty =
        BindableProperty<DrawingShape, DrawingLineJoin>.Create(nameof(StrokeLineJoin), DrawingLineJoin.Round,
            validateValue: static (_, value) => value is DrawingLineJoin.Round or DrawingLineJoin.Bevel or DrawingLineJoin.Miter,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingShape, double> StrokeMiterLimitProperty =
        BindableProperty<DrawingShape, double>.Create(nameof(StrokeMiterLimit), 4,
            validateValue: static (_, value) => Finite(value) && value >= 1,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingShape, DrawingDashArray> StrokeDashArrayProperty =
        BindableProperty<DrawingShape, DrawingDashArray>.Create(nameof(StrokeDashArray), DrawingDashArray.Empty,
            validateValue: static (_, value) => value is not null,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingShape, double> StrokeDashOffsetProperty =
        BindableProperty<DrawingShape, double>.Create(nameof(StrokeDashOffset), 0,
            validateValue: static (_, value) => Finite(value), options: BindablePropertyOptions.AffectsMeasure);

    public Brush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public double StrokeThickness { get => GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }
    public ImageStretch Stretch { get => GetValue(StretchProperty); set => SetValue(StretchProperty, value); }
    public DrawingLineCap StrokeLineCap { get => GetValue(StrokeLineCapProperty); set => SetValue(StrokeLineCapProperty, value); }
    public DrawingLineJoin StrokeLineJoin { get => GetValue(StrokeLineJoinProperty); set => SetValue(StrokeLineJoinProperty, value); }
    public double StrokeMiterLimit { get => GetValue(StrokeMiterLimitProperty); set => SetValue(StrokeMiterLimitProperty, value); }
    public DrawingDashArray StrokeDashArray { get => GetValue(StrokeDashArrayProperty); set => SetValue(StrokeDashArrayProperty, value); }
    public double StrokeDashOffset { get => GetValue(StrokeDashOffsetProperty); set => SetValue(StrokeDashOffsetProperty, value); }
    protected static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && Math.Abs(value) <= 1e8;
    protected override bool DrawOwnBackground => false;
    private bool _pointerOver, _pressed;
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (_pointerOver && IsInputEnabled) yield return "pointerover";
        if (_pressed && IsInputEnabled) yield return "pressed";
    }
    public override void OnPointerEntered(PointerEventArgs? e = null)
    { if (!_pointerOver && IsInputEnabled) { _pointerOver = true; InvalidateVisual(); } base.OnPointerEntered(e); }
    public override void OnPointerExited(PointerEventArgs? e = null)
    { if (_pointerOver || _pressed) { _pointerOver = _pressed = false; InvalidateVisual(); } base.OnPointerExited(e); }
    public override void OnPointerPressed(PointerEventArgs? e = null)
    { if (!_pressed && IsInputEnabled && e?.IsSecondaryMouseButton != true) { _pressed = true; InvalidateVisual(); } base.OnPointerPressed(e); }
    public override void OnPointerReleased(PointerEventArgs? e = null)
    { if (_pressed && e?.IsSecondaryMouseButton != true) { _pressed = false; InvalidateVisual(); } base.OnPointerReleased(e); }
    public override void OnPointerCancelled(PointerEventArgs? e = null)
    { if (_pressed) { _pressed = false; InvalidateVisual(); } base.OnPointerCancelled(e); }
    protected override void OnEffectiveInputStateChanged()
    { if (!IsInputEnabled) _pointerOver = _pressed = false; base.OnEffectiveInputStateChanged(); }
    protected virtual bool UsesLayoutSize => false;
    protected abstract DrawingGeometry? CreateGeometry(Size size);
    // Layout-independent sources (Data/Points/Line) survive measure, stretch and brush changes.
    private DrawingGeometry? _source;
    private bool _sourceValid;
    private DrawingGeometry? _rendered;
    private DrawingPathGeometrySnapshot? _hitGeometry;
    private DrawingPath? _strokeOutline;
    private DrawingStrokeStyle? _strokeStyle;
    private Size _cachedSize;
    private bool _geometryValid;
    private double StrokeWidth => Stroke is not null ? StrokeThickness : 0;
    /// <summary>Override when a custom shape uses inherited/layout properties to create its
    /// source geometry. Built-in vector sources do not depend on font or parent-space placement.</summary>
    protected virtual bool AffectsSourceGeometry(BindableProperty property) =>
        property == CornerRadiusProperty && UsesLayoutSize ||
        (property.Options & BindablePropertyOptions.AffectsMeasure) != 0 &&
        property.OwnerType != typeof(DrawingElement) && property.OwnerType != typeof(DrawingControl) &&
        property.OwnerType != typeof(DrawingShape);
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        var strokePresenceChanged = property == StrokeProperty && (oldValue is null) != (newValue is null);
        if (AffectsSourceGeometry(property))
        { _source = null; _sourceValid = false; ClearGeometry(); }
        else if (property == StretchProperty || property == StrokeThicknessProperty || strokePresenceChanged)
            ClearGeometry();
        else if (property == StrokeLineCapProperty || property == StrokeLineJoinProperty ||
            property == StrokeDashArrayProperty || property == StrokeDashOffsetProperty || property == StrokeMiterLimitProperty)
        { _strokeOutline = null; _strokeStyle = null; PublishInkBounds(); }
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        // A color/brush replacement with an unchanged width only changes ink.
        // Null <-> painted stroke changes the natural extent/inset and still remeasures.
        if (strokePresenceChanged) InvalidateMeasure();
    }
    private void ResetRenderedGeometry()
    { _geometryValid = false; _rendered = null; _hitGeometry = null; _strokeOutline = null; _strokeStyle = null; }
    private void ClearGeometry()
    { ResetRenderedGeometry(); LocalInkBounds = null; }
    protected override void ArrangeOverride(Size size)
    {
        base.ArrangeOverride(size);
        RenderGeometry();
    }
    protected override void OnReleaseDrawingResources()
    { _source = null; _sourceValid = false; ClearGeometry(); base.OnReleaseDrawingResources(); }
    private DrawingGeometry? SourceGeometry(Size size)
    {
        if (UsesLayoutSize) return CreateGeometry(size);
        if (!_sourceValid) { _source = CreateGeometry(Size.Zero); _sourceValid = true; }
        return _source;
    }
    protected override Size MeasureOverride(Size constraint)
    {
        if (UsesLayoutSize) return Size.Zero;
        var geometry = SourceGeometry(Size.Zero);
        if (geometry?.Bounds is not Rect bounds) return Size.Zero;
        var stroke = StrokeWidth;
        if (Stretch == ImageStretch.None)
            return new(Math.Max(0, bounds.Right + stroke / 2), Math.Max(0, bounds.Bottom + stroke / 2));
        var available = new Size(double.IsInfinity(constraint.Width) ? bounds.Width + stroke : constraint.Width,
            double.IsInfinity(constraint.Height) ? bounds.Height + stroke : constraint.Height);
        var scale = Scale(bounds, available, stroke);
        return new(Math.Min(available.Width, bounds.Width * scale.Width + stroke),
            Math.Min(available.Height, bounds.Height * scale.Height + stroke));
    }
    private Size Scale(Rect bounds, Size size, double stroke)
    {
        var x = bounds.Width > 0 ? Math.Max(0, size.Width - stroke) / bounds.Width : double.PositiveInfinity;
        var y = bounds.Height > 0 ? Math.Max(0, size.Height - stroke) / bounds.Height : double.PositiveInfinity;
        if (double.IsInfinity(x)) x = double.IsInfinity(y) ? 1 : y;
        if (double.IsInfinity(y)) y = x;
        if (Stretch != ImageStretch.Fill) x = y = Stretch == ImageStretch.Uniform ? Math.Min(x, y) : Math.Max(x, y);
        return new(x, y);
    }
    private DrawingGeometry? RenderGeometry()
    {
        var size = new Size(LayoutRect.Width, LayoutRect.Height);
        if (_geometryValid && _cachedSize.Equals(size)) return _rendered;
        ResetRenderedGeometry(); _cachedSize = size;
        var source = SourceGeometry(size);
        if (source?.Bounds is Rect bounds && !UsesLayoutSize && Stretch != ImageStretch.None)
        {
            var scale = Scale(bounds, size, StrokeWidth);
            if (scale.Width <= 0 || scale.Height <= 0) source = null;
            else source = source.Transform(DrawingTransform.Translation(
                (size.Width - bounds.Width * scale.Width) / 2 - bounds.X * scale.Width,
                (size.Height - bounds.Height * scale.Height) / 2 - bounds.Y * scale.Height)
                .Concat(DrawingTransform.Scaling(scale.Width, scale.Height)));
        }
        _rendered = source; _geometryValid = true;
        PublishInkBounds();
        return source;
    }
    /// <summary>Extra conservative coverage for renderers/presenters drawing beyond exact vector ink.</summary>
    protected virtual double InkBoundsPadding => 0;
    private void PublishInkBounds()
    {
        // Keep the old bounds until a replacement is ready: no null->bounds invalidation
        // round trip during every arrange. Property invalidation still records old/new damage.
        if (_rendered?.Bounds is Rect ink)
        {
            var radius = StrokeWidth / 2 * Math.Max(StrokeLineCap == DrawingLineCap.Square ? Math.Sqrt(2) : 1,
                StrokeLineJoin == DrawingLineJoin.Miter ? StrokeMiterLimit : 1) + InkBoundsPadding;
            LocalInkBounds = new Rect(ink.X - radius, ink.Y - radius, ink.Width + radius * 2, ink.Height + radius * 2);
        }
        else LocalInkBounds = null;
    }
    private DrawingStrokeStyle? StrokeStyle()
        => StrokeWidth <= 0 ? null : _strokeStyle ??= new DrawingStrokeStyle(StrokeWidth,
            StrokeLineCap, StrokeLineJoin, StrokeDashArray.Values.ToArray(), StrokeDashOffset, StrokeMiterLimit);
    protected override void OnDraw(IDrawingContext context)
    {
        var geometry = RenderGeometry();
        if (geometry?.Bounds is not Rect bounds) return;
        if (Fill is { } fill) DrawingBrushPainter.FillPath(context, geometry.Path, bounds, ResolveBrushPresentation(fill)!, geometry.FillRule);
        if (Stroke is not { } stroke || StrokeStyle() is not { } style) return;
        if (stroke is SolidColorBrush solid && context is IStyledStrokeDrawingContext styled)
            styled.StrokePath(geometry.Path, DrawingBrushPainter.SolidColor(solid), style);
        else
        {
            if (_strokeOutline is null)
            {
                using var timing = RenderPerformanceDiagnostics.Begin("Shape.StrokeFill", "Compound mask");
                _strokeOutline = geometry.Path.StrokeToFillPath(style);
            }
            if (_strokeOutline.Bounds is Rect ink)
                DrawingBrushPainter.FillPath(context, _strokeOutline, ink, ResolveBrushPresentation(stroke)!, DrawingFillRule.NonZero);
        }
    }
    public bool ContainsPoint(Point localPoint)
    {
        if (IsDisposed || !Finite(localPoint.X) || !Finite(localPoint.Y)) return false;
        if (Fill is null && StrokeWidth <= 0) return false;
        var geometry = RenderGeometry(); if (geometry?.Bounds is not Rect bounds) return false;
        var radius = StrokeWidth / 2 * (StrokeLineCap == DrawingLineCap.Square ? Math.Sqrt(2) : 1);
        if (localPoint.X < bounds.Left - radius || localPoint.X > bounds.Right + radius ||
            localPoint.Y < bounds.Top - radius || localPoint.Y > bounds.Bottom + radius) return false;
        _hitGeometry ??= geometry.Path.CreateGeometrySnapshot();
        return Fill is not null && _hitGeometry.FillContains(localPoint, geometry.FillRule) ||
            StrokeStyle() is { } style && _hitGeometry.StrokeContains(localPoint, style);
    }
}
