using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls;
public enum TimelineLayoutPart { Decoration, Indicator, Title, Content, Rail }
/// <summary>Optional slot layout. Templates supply node size, spacing, text and rail visuals.</summary>
public class DrawingTimelineLayout : DrawingPanel
{
    public static readonly BindableProperty<DrawingElement, TimelineLayoutPart> PartProperty = BindableProperty<DrawingElement, TimelineLayoutPart>.CreateAttached("TimelinePart", TimelineLayoutPart.Decoration, options: BindablePropertyOptions.AffectsParentMeasure);
    public static TimelineLayoutPart GetPart(DrawingElement child) => child.GetValue(PartProperty);
    public static void SetPart(DrawingElement child, TimelineLayoutPart value) => child.SetValue(PartProperty, value);
    public static readonly BindableProperty<DrawingTimelineLayout, Orientation> OrientationProperty = BindableProperty<DrawingTimelineLayout, Orientation>.Create(nameof(Orientation), Orientation.Vertical, options: BindablePropertyOptions.AffectsMeasure);
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public static readonly BindableProperty<DrawingTimelineLayout, TimelinePlacement> PlacementProperty = BindableProperty<DrawingTimelineLayout, TimelinePlacement>.Create(nameof(Placement), TimelinePlacement.Start, options: BindablePropertyOptions.AffectsMeasure);
    public TimelinePlacement Placement { get => GetValue(PlacementProperty); set => SetValue(PlacementProperty, value); }
    public static readonly BindableProperty<DrawingTimelineLayout, bool> HasOppositeLaneProperty = BindableProperty<DrawingTimelineLayout, bool>.Create(nameof(HasOppositeLane), false, options: BindablePropertyOptions.AffectsMeasure);
    public bool HasOppositeLane { get => GetValue(HasOppositeLaneProperty); set => SetValue(HasOppositeLaneProperty, value); }
    public static readonly BindableProperty<DrawingTimelineLayout, bool> IsLastProperty = BindableProperty<DrawingTimelineLayout, bool>.Create(nameof(IsLast), false, options: BindablePropertyOptions.AffectsMeasure);
    public bool IsLast { get => GetValue(IsLastProperty); set => SetValue(IsLastProperty, value); }
    public static readonly BindableProperty<DrawingTimelineLayout, double> TitleWidthProperty = BindableProperty<DrawingTimelineLayout, double>.Create(nameof(TitleWidth), 0d, validateValue: static (_, value) => value >= 0 && !double.IsInfinity(value), options: BindablePropertyOptions.AffectsMeasure);
    public double TitleWidth { get => GetValue(TitleWidthProperty); set => SetValue(TitleWidthProperty, value); }
    public static readonly BindableProperty<DrawingTimelineLayout, double> GapProperty = BindableProperty<DrawingTimelineLayout, double>.Create(nameof(Gap), 16d, validateValue: static (_, value) => value >= 0 && !double.IsInfinity(value), options: BindablePropertyOptions.AffectsMeasure);
    public double Gap { get => GetValue(GapProperty); set => SetValue(GapProperty, value); }
    public static readonly BindableProperty<DrawingTimelineLayout, double> ItemSpacingProperty = BindableProperty<DrawingTimelineLayout, double>.Create(nameof(ItemSpacing), 20d, validateValue: static (_, value) => value >= 0 && !double.IsInfinity(value), options: BindablePropertyOptions.AffectsMeasure);
    public double ItemSpacing { get => GetValue(ItemSpacingProperty); set => SetValue(ItemSpacingProperty, value); }
    public static readonly BindableProperty<DrawingTimelineLayout, double> RailThicknessProperty = BindableProperty<DrawingTimelineLayout, double>.Create(nameof(RailThickness), 2d, validateValue: static (_, value) => value >= 0 && !double.IsInfinity(value), options: BindablePropertyOptions.AffectsMeasure);
    public double RailThickness { get => GetValue(RailThicknessProperty); set => SetValue(RailThicknessProperty, value); }
    public static readonly BindableProperty<DrawingTimelineLayout, double> NodeOffsetProperty = BindableProperty<DrawingTimelineLayout, double>.Create(nameof(NodeOffset), 6d, validateValue: static (_, value) => value >= 0 && !double.IsInfinity(value), options: BindablePropertyOptions.AffectsMeasure);
    public double NodeOffset { get => GetValue(NodeOffsetProperty); set => SetValue(NodeOffsetProperty, value); }
    public static readonly BindableProperty<DrawingTimelineLayout, double> RailInsetProperty = BindableProperty<DrawingTimelineLayout, double>.Create(nameof(RailInset), 0d, validateValue: static (_, value) => value >= 0 && !double.IsInfinity(value), options: BindablePropertyOptions.AffectsArrange);
    /// <summary>Distance from node center to the rail start. Zero uses the full indicator slot.</summary>
    public double RailInset { get => GetValue(RailInsetProperty); set => SetValue(RailInsetProperty, value); }
    private DrawingElement? Part(TimelineLayoutPart role) => Children.OfType<DrawingElement>().FirstOrDefault(child => child.IsVisible && !child.IsDisposed && GetPart(child) == role);
    private double Axis(double width, double node)
    {
        var half = node / 2;
        if (!HasOppositeLane) return Placement == TimelinePlacement.Start ? half : Math.Max(half, width - half);
        var lane = TitleWidth > 0 ? TitleWidth : width / 2;
        return Math.Max(half, Math.Min(width - half, lane));
    }
    protected override Size MeasureOverride(Size constraint)
    {
        var icon = Part(TimelineLayoutPart.Indicator); var title = Part(TimelineLayoutPart.Title); var content = Part(TimelineLayoutPart.Content);
        icon?.Measure(double.PositiveInfinity, double.PositiveInfinity); var node = icon?.DesiredSize ?? Size.Zero;
        var vertical = Orientation == Orientation.Vertical;
        var width = constraint.Width;
        if (double.IsInfinity(width))
        {
            content?.Measure(double.PositiveInfinity, double.PositiveInfinity); title?.Measure(double.PositiveInfinity, double.PositiveInfinity);
            var bodyWidth = content?.DesiredSize.Width ?? 0; var titleWidth = title?.DesiredSize.Width ?? 0;
            width = vertical ? HasOppositeLane ? 2 * Math.Max(bodyWidth, titleWidth) + node.Width + 2 * Gap : bodyWidth + node.Width + Gap
                : Math.Max(node.Width, Math.Max(bodyWidth, titleWidth)) + Gap;
            if (vertical && HasOppositeLane && TitleWidth > 0) width = Math.Max(width, TitleWidth + node.Width / 2 + Gap + bodyWidth);
        }
        var axis = Axis(width, node.Width);
        var before = Math.Max(0, axis - node.Width / 2 - Gap); var after = Math.Max(0, width - axis - node.Width / 2 - Gap);
        content?.Measure(vertical ? Placement == TimelinePlacement.Start ? after : before : Math.Max(0, width - Gap), double.PositiveInfinity);
        title?.Measure(vertical ? Placement == TimelinePlacement.Start ? before : after : Math.Max(0, width - Gap), double.PositiveInfinity);
        var body = content?.DesiredSize ?? Size.Zero; var label = title?.DesiredSize ?? Size.Zero;
        var height = vertical ? Math.Max(node.Height + NodeOffset, Math.Max(body.Height, label.Height)) + (IsLast ? 0 : ItemSpacing)
            : node.Height + (HasOppositeLane ? 2 * (Gap + Math.Max(body.Height, label.Height)) : Gap + body.Height);
        return new(Math.Min(constraint.Width, width), Math.Min(constraint.Height, height));
    }
    protected override void ArrangeOverride(Size size)
    {
        var icon = Part(TimelineLayoutPart.Indicator); var title = Part(TimelineLayoutPart.Title); var content = Part(TimelineLayoutPart.Content); var rail = Part(TimelineLayoutPart.Rail);
        var node = icon?.DesiredSize ?? Size.Zero; var start = Placement == TimelinePlacement.Start;
        if (Orientation == Orientation.Vertical)
        {
            var axis = Axis(size.Width, node.Width); var before = Math.Max(0, axis - node.Width / 2 - Gap);
            var afterX = axis + node.Width / 2 + Gap; var after = Math.Max(0, size.Width - afterX);
            icon?.Arrange(new Rect(axis - node.Width / 2, NodeOffset, node.Width, node.Height));
            content?.Arrange(new Rect(start ? afterX : 0, 0, start ? after : before, content.DesiredSize.Height));
            title?.Arrange(new Rect(start ? 0 : afterX, 0, start ? before : after, title.DesiredSize.Height));
            var railStart = NodeOffset + node.Height / 2 + (RailInset > 0 ? RailInset : node.Height / 2);
            rail?.Arrange(new Rect(axis - RailThickness / 2, railStart, IsLast ? 0 : RailThickness, Math.Max(0, size.Height - railStart)));
        }
        else
        {
            var axis = HasOppositeLane ? size.Height / 2 : start ? node.Height / 2 : size.Height - node.Height / 2;
            icon?.Arrange(new Rect(0, axis - node.Height / 2, node.Width, node.Height));
            content?.Arrange(new Rect(0, start ? axis + node.Height / 2 + Gap : Math.Max(0, axis - node.Height / 2 - Gap - content.DesiredSize.Height), Math.Max(0, size.Width - Gap), content.DesiredSize.Height));
            title?.Arrange(new Rect(0, start ? Math.Max(0, axis - node.Height / 2 - Gap - title.DesiredSize.Height) : axis + node.Height / 2 + Gap, Math.Max(0, size.Width - Gap), title.DesiredSize.Height));
            var railStart = node.Width / 2 + (RailInset > 0 ? RailInset : node.Width / 2);
            rail?.Arrange(new Rect(railStart, axis - RailThickness / 2, IsLast ? 0 : Math.Max(0, size.Width - railStart), RailThickness));
        }
        foreach (var child in Children.OfType<DrawingElement>()) if (GetPart(child) == TimelineLayoutPart.Decoration) child.Arrange(new Rect(size));
    }
}
