using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls;
public enum DividerLayoutPart { Content, Before, After }
/// <summary>Optional, theme-independent split-line layout. All dimensions come from the template.</summary>
public class DrawingDividerLayout : DrawingPanel
{
    public static readonly BindableProperty<DrawingElement, DividerLayoutPart> PartProperty = BindableProperty<DrawingElement, DividerLayoutPart>.CreateAttached("DividerPart", DividerLayoutPart.Content, options: BindablePropertyOptions.AffectsParentMeasure);
    public static DividerLayoutPart GetPart(DrawingElement child) => child.GetValue(PartProperty);
    public static void SetPart(DrawingElement child, DividerLayoutPart value) => child.SetValue(PartProperty, value);
    public static readonly BindableProperty<DrawingDividerLayout, Orientation> OrientationProperty = BindableProperty<DrawingDividerLayout, Orientation>.Create(nameof(Orientation), Orientation.Horizontal, options: BindablePropertyOptions.AffectsMeasure);
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public static readonly BindableProperty<DrawingDividerLayout, DividerTitlePlacement> TitlePlacementProperty = BindableProperty<DrawingDividerLayout, DividerTitlePlacement>.Create(nameof(TitlePlacement), DividerTitlePlacement.Center, options: BindablePropertyOptions.AffectsArrange);
    public DividerTitlePlacement TitlePlacement { get => GetValue(TitlePlacementProperty); set => SetValue(TitlePlacementProperty, value); }
    public static readonly BindableProperty<DrawingDividerLayout, double?> TitleMarginProperty = BindableProperty<DrawingDividerLayout, double?>.Create(nameof(TitleMargin), null, validateValue: static (_, value) => value is null || value >= 0 && !double.IsInfinity(value.Value), options: BindablePropertyOptions.AffectsArrange);
    public double? TitleMargin { get => GetValue(TitleMarginProperty); set => SetValue(TitleMarginProperty, value); }
    public static readonly BindableProperty<DrawingDividerLayout, bool> HasTitleProperty = BindableProperty<DrawingDividerLayout, bool>.Create(nameof(HasTitle), false, options: BindablePropertyOptions.AffectsMeasure);
    public bool HasTitle { get => GetValue(HasTitleProperty); set => SetValue(HasTitleProperty, value); }
    public static readonly BindableProperty<DrawingDividerLayout, Thickness> LineThicknessProperty = BindableProperty<DrawingDividerLayout, Thickness>.Create(nameof(LineThickness), new Thickness(1d), validateValue: static (_, value) => IsValidThickness(value), options: BindablePropertyOptions.AffectsMeasure);
    public Thickness LineThickness { get => GetValue(LineThicknessProperty); set => SetValue(LineThicknessProperty, value); }
    public static readonly BindableProperty<DrawingDividerLayout, double> ContentGapProperty = BindableProperty<DrawingDividerLayout, double>.Create(nameof(ContentGap), 0d, validateValue: static (_, value) => value >= 0 && !double.IsInfinity(value), options: BindablePropertyOptions.AffectsMeasure);
    public double ContentGap { get => GetValue(ContentGapProperty); set => SetValue(ContentGapProperty, value); }
    public static readonly BindableProperty<DrawingDividerLayout, double> EdgeRatioProperty = BindableProperty<DrawingDividerLayout, double>.Create(nameof(EdgeRatio), 0d, validateValue: static (_, value) => value >= 0 && value <= .5, options: BindablePropertyOptions.AffectsArrange);
    public double EdgeRatio { get => GetValue(EdgeRatioProperty); set => SetValue(EdgeRatioProperty, value); }
    private static bool IsValidThickness(Thickness value) => IsValidSide(value.Left) && IsValidSide(value.Top) && IsValidSide(value.Right) && IsValidSide(value.Bottom);
    private static bool IsValidSide(double value) => value >= 0 && !double.IsNaN(value) && !double.IsInfinity(value);
    private DrawingElement? Part(DividerLayoutPart role) => Children.OfType<DrawingElement>().FirstOrDefault(child => !child.IsDisposed && child.IsVisible && GetPart(child) == role);
    protected override Size MeasureOverride(Size constraint)
    {
        var lineThickness = LineThickness.Max;
        if (Orientation == Orientation.Vertical) return new(Math.Min(constraint.Width, lineThickness), 0);
        var content = HasTitle ? Part(DividerLayoutPart.Content) : null;
        content?.Measure(Math.Max(0, constraint.Width - 2 * ContentGap), constraint.Height);
        var width = double.IsInfinity(constraint.Width) ? (content?.DesiredSize.Width ?? 0) + (HasTitle ? 2 * ContentGap : 0) : constraint.Width;
        return new(width, Math.Min(constraint.Height, Math.Max(lineThickness, content?.DesiredSize.Height ?? 0)));
    }
    protected override void ArrangeOverride(Size size)
    {
        var lineThickness = LineThickness.Max;
        var before = Part(DividerLayoutPart.Before); var after = Part(DividerLayoutPart.After); var content = Part(DividerLayoutPart.Content);
        if (Orientation == Orientation.Vertical)
        { before?.Arrange(new Rect(Math.Max(0, (size.Width - lineThickness) / 2), 0, Math.Min(size.Width, lineThickness), size.Height)); after?.Arrange(new Rect()); content?.Arrange(new Rect()); return; }
        var y = Math.Max(0, (size.Height - lineThickness) / 2);
        if (!HasTitle || content is null)
        { before?.Arrange(new Rect(0, y, size.Width, Math.Min(size.Height, lineThickness))); after?.Arrange(new Rect()); content?.Arrange(new Rect()); return; }
        var gap = Math.Min(ContentGap, size.Width / 2); var width = Math.Min(content.DesiredSize.Width, Math.Max(0, size.Width - 2 * gap));
        var spare = Math.Max(0, size.Width - width - 2 * gap); var edge = Math.Min(spare, TitleMargin ?? size.Width * EdgeRatio);
        var left = TitlePlacement == DividerTitlePlacement.Center ? spare / 2 : TitlePlacement == DividerTitlePlacement.Start ? edge : spare - edge;
        before?.Arrange(new Rect(0, y, left, Math.Min(size.Height, lineThickness)));
        content.Arrange(new Rect(left + gap, Math.Max(0, (size.Height - content.DesiredSize.Height) / 2), width, Math.Min(size.Height, content.DesiredSize.Height)));
        after?.Arrange(new Rect(left + 2 * gap + width, y, Math.Max(0, spare - left), Math.Min(size.Height, lineThickness)));
    }
}
