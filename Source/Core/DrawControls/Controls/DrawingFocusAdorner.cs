using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional focus decoration for a control template or an AdornerLayer.
/// The theme controls visibility and appearance; this visual never changes keyboard focus.</summary>
public class DrawingFocusAdorner : DrawingAdorner, IDrawingFocusInkSource
{
    public static readonly BindableProperty<DrawingFocusAdorner, double> OffsetProperty =
        BindableProperty<DrawingFocusAdorner, double>.Create(nameof(Offset), 0d,
            validateValue: static (_, value) => value >= 0 && !double.IsNaN(value) && !double.IsInfinity(value),
            options: BindablePropertyOptions.AffectsRender);
    /// <summary>Gap between the adorned bounds and the inner edge of the outline, in DIP.</summary>
    public double Offset { get => GetValue(OffsetProperty); set => SetValue(OffsetProperty, value); }
    public static readonly BindableProperty<DrawingFocusAdorner, bool> IsInsetProperty =
        BindableProperty<DrawingFocusAdorner, bool>.Create(nameof(IsInset), false, options: BindablePropertyOptions.AffectsRender);
    /// <summary>Draw within the adorned bounds instead of outside them, without changing layout or clipping.</summary>
    public bool IsInset { get => GetValue(IsInsetProperty); set => SetValue(IsInsetProperty, value); }
    private DrawingPath? _outlineSource, _outlineFill;
    private double _outlineWidth;

    // Decorations must not change the size of the content they decorate.
    protected override Size MeasureOverride(Size constraint) { base.MeasureOverride(constraint); return Size.Zero; }
    protected override void ArrangeOverride(Size size) { base.ArrangeOverride(size); UpdateInk(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == OffsetProperty || property == BorderThicknessProperty || property == IsInsetProperty) UpdateInk();
    }
    private void UpdateInk()
    {
        var spread = IsInset ? 0 : Offset + BorderThickness.Max;
        LocalInkBounds = new Rect(-spread, -spread, LayoutRect.Width + 2 * spread, LayoutRect.Height + 2 * spread);
    }
    Rect? IDrawingFocusInkSource.FocusInkBounds =>
        !IsInset && BorderBrush is not null && BorderThickness.Max > 0 ? LocalInkBounds : null;

    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context);
        var borderWidth = BorderThickness.Max;
        if (LayoutRect.Width <= 0 || LayoutRect.Height <= 0 || BorderBrush is not { } brush || borderWidth <= 0) return;
        var spread = (IsInset ? -1 : 1) * (Offset + borderWidth / 2);
        var bounds = new Rect(-spread, -spread, LayoutRect.Width + 2 * spread, LayoutRect.Height + 2 * spread);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var corners = CornerRadius;
        var path = DrawingRoundedRectangle.GetPath(bounds, corners.Deflate(-spread));
        if (brush is SolidColorBrush solid) { context.StrokePath(path, DrawingBrushPainter.SolidColor(solid), borderWidth); return; }
        if (!ReferenceEquals(path, _outlineSource) || _outlineWidth != borderWidth)
        {
            _outlineSource = path; _outlineWidth = borderWidth;
            _outlineFill = path.StrokeToFillPath(new DrawingStrokeStyle(borderWidth));
        }
        DrawingBrushPainter.FillPath(context, _outlineFill!, LocalInkBounds!.Value, brush);
    }
}
