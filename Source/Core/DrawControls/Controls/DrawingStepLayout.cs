using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public enum StepLayoutPart { Decoration, Indicator, Header, Description, Content, Connector }

/// <summary>Optional role-based item layout. Templates supply all visuals, dimensions and spacing.</summary>
public class DrawingStepLayout : DrawingPanel
{
    public static readonly BindableProperty<DrawingElement, StepLayoutPart> PartProperty =
        BindableProperty<DrawingElement, StepLayoutPart>.CreateAttached("Part", StepLayoutPart.Decoration, options: BindablePropertyOptions.AffectsParentMeasure);
    public static StepLayoutPart GetPart(DrawingElement child) => child.GetValue(PartProperty);
    public static void SetPart(DrawingElement child, StepLayoutPart value) => child.SetValue(PartProperty, value);
    public static readonly BindableProperty<DrawingStepLayout, Orientation> OrientationProperty = BindableProperty<DrawingStepLayout, Orientation>.Create(nameof(Orientation), Orientation.Horizontal, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepLayout, StepsTitlePlacement> TitlePlacementProperty = BindableProperty<DrawingStepLayout, StepsTitlePlacement>.Create(nameof(TitlePlacement), StepsTitlePlacement.Horizontal, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepLayout, bool> IsLastProperty = BindableProperty<DrawingStepLayout, bool>.Create(nameof(IsLast), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepLayout, double> GapProperty = Metric(nameof(Gap), 8);
    public static readonly BindableProperty<DrawingStepLayout, double> DescriptionGapProperty = Metric(nameof(DescriptionGap), 4);
    public static readonly BindableProperty<DrawingStepLayout, double> ItemSpacingProperty = Metric(nameof(ItemSpacing), 24);
    public static readonly BindableProperty<DrawingStepLayout, double> ConnectorGapProperty = Metric(nameof(ConnectorGap), 8);
    public static readonly BindableProperty<DrawingStepLayout, double> ConnectorThicknessProperty = Metric(nameof(ConnectorThickness), 1);
    public static readonly BindableProperty<DrawingStepLayout, double> ConnectorExtentProperty = Metric(nameof(ConnectorExtent), 0);
    public static readonly BindableProperty<DrawingStepLayout, double> BottomPaddingProperty = Metric(nameof(BottomPadding), 0);
    private static BindableProperty<DrawingStepLayout, double> Metric(string name, double value) => BindableProperty<DrawingStepLayout, double>.Create(name, value,
        validateValue: static (_, number) => number >= 0 && !double.IsInfinity(number), options: BindablePropertyOptions.AffectsMeasure);
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public StepsTitlePlacement TitlePlacement { get => GetValue(TitlePlacementProperty); set => SetValue(TitlePlacementProperty, value); }
    public bool IsLast { get => GetValue(IsLastProperty); set => SetValue(IsLastProperty, value); }
    public double Gap { get => GetValue(GapProperty); set => SetValue(GapProperty, value); }
    public double DescriptionGap { get => GetValue(DescriptionGapProperty); set => SetValue(DescriptionGapProperty, value); }
    public double ItemSpacing { get => GetValue(ItemSpacingProperty); set => SetValue(ItemSpacingProperty, value); }
    public double ConnectorGap { get => GetValue(ConnectorGapProperty); set => SetValue(ConnectorGapProperty, value); }
    public double ConnectorThickness { get => GetValue(ConnectorThicknessProperty); set => SetValue(ConnectorThicknessProperty, value); }
    public double ConnectorExtent { get => GetValue(ConnectorExtentProperty); set => SetValue(ConnectorExtentProperty, value); }
    public double BottomPadding { get => GetValue(BottomPaddingProperty); set => SetValue(BottomPaddingProperty, value); }
    private DrawingElement? Part(StepLayoutPart role) => Children.OfType<DrawingElement>().FirstOrDefault(child => child.IsVisible && !child.IsDisposed && GetPart(child) == role);
    protected override Size MeasureOverride(Size constraint)
    {
        var indicator = Part(StepLayoutPart.Indicator); var body = Part(StepLayoutPart.Content) ?? Part(StepLayoutPart.Header); var description = Part(StepLayoutPart.Description);
        indicator?.Measure(double.PositiveInfinity, double.PositiveInfinity); var icon = indicator?.DesiredSize ?? Size.Zero;
        var below = Orientation == Orientation.Horizontal && TitlePlacement == StepsTitlePlacement.Vertical;
        var reserved = below ? 0 : icon.Width + Gap + (!IsLast && ConnectorExtent > 0 && Orientation == Orientation.Horizontal ? ConnectorExtent + ConnectorGap : 0);
        var width = Math.Max(0, constraint.Width - reserved);
        body?.Measure(width, double.PositiveInfinity); description?.Measure(width, double.PositiveInfinity);
        var bodyHeight = (body?.DesiredSize.Height ?? 0) + (description is null ? 0 : DescriptionGap + description.DesiredSize.Height);
        var bodyWidth = Math.Max(body?.DesiredSize.Width ?? 0, description?.DesiredSize.Width ?? 0);
        var height = below ? icon.Height + Gap + bodyHeight : Math.Max(icon.Height, bodyHeight);
        if (Orientation == Orientation.Vertical && !IsLast) height += ItemSpacing;
        return new(Math.Min(constraint.Width, below ? Math.Max(icon.Width, bodyWidth) : reserved + bodyWidth), Math.Min(constraint.Height, height + BottomPadding));
    }
    protected override void ArrangeOverride(Size size)
    {
        var indicator = Part(StepLayoutPart.Indicator); var body = Part(StepLayoutPart.Content) ?? Part(StepLayoutPart.Header);
        var description = Part(StepLayoutPart.Description); var connector = Part(StepLayoutPart.Connector);
        var icon = indicator?.DesiredSize ?? Size.Zero;
        var below = Orientation == Orientation.Horizontal && TitlePlacement == StepsTitlePlacement.Vertical;
        var x = below ? (size.Width - icon.Width) / 2 : 0d;
        indicator?.Arrange(new Rect(x, 0, icon.Width, icon.Height));
        var bodyX = below ? 0 : icon.Width + Gap;
        var bodyY = below ? icon.Height + Gap : Math.Max(0, (icon.Height - (body?.DesiredSize.Height ?? 0)) / 2);
        var bodyWidth = Math.Max(0, size.Width - bodyX - (!below && !IsLast && Orientation == Orientation.Horizontal && ConnectorExtent > 0 ? ConnectorExtent + ConnectorGap : 0));
        var bodyHeight = body?.DesiredSize.Height ?? 0;
        body?.Arrange(new Rect(bodyX, bodyY, bodyWidth, bodyHeight));
        description?.Arrange(new Rect(bodyX, bodyY + bodyHeight + DescriptionGap, bodyWidth, description.DesiredSize.Height));
        var line = new Rect(0, 0, 0, 0);
        if (!IsLast)
        {
            if (Orientation == Orientation.Vertical) line = new Rect((icon.Width - ConnectorThickness) / 2, icon.Height + ConnectorGap,
                ConnectorThickness, Math.Max(0, size.Height - icon.Height - 2 * ConnectorGap));
            else if (below) line = new Rect(size.Width / 2 + icon.Width / 2 + ConnectorGap, (icon.Height - ConnectorThickness) / 2,
                Math.Max(0, size.Width - icon.Width - 2 * ConnectorGap), ConnectorThickness);
            else
            {
                var start = ConnectorExtent > 0 ? size.Width - ConnectorExtent : bodyX + (body?.DesiredSize.Width ?? 0) + ConnectorGap;
                line = new Rect(Math.Max(0, start), (icon.Height - ConnectorThickness) / 2, Math.Max(0, size.Width - start - (ConnectorExtent > 0 ? 0 : ConnectorGap)), ConnectorThickness);
            }
        }
        connector?.Arrange(line);
        foreach (var child in Children.OfType<DrawingElement>()) if (GetPart(child) == StepLayoutPart.Decoration) child.Arrange(new Rect(size));
    }
}
