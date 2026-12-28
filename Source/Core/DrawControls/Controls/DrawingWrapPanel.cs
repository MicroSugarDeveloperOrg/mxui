using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Linear wrapped layout. Zero item dimensions use each child's desired size.</summary>
public class DrawingWrapPanel : DrawingPanel, IDrawingWrapPanel
{
    static DrawingWrapPanel() => ClipToBoundsProperty.OverrideMetadata<DrawingWrapPanel, bool>(false);
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingWrapPanel);
    public override Type? ChildClipStateOwner => typeof(DrawingWrapPanel);
    public static readonly BindableProperty<DrawingWrapPanel, Orientation> OrientationProperty =
        BindableProperty<DrawingWrapPanel, Orientation>.Create(nameof(Orientation), Orientation.Horizontal,
            validateValue: static (_, v) => v is Orientation.Horizontal or Orientation.Vertical, options: BindablePropertyOptions.AffectsMeasure);
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.Zero)]
    public static readonly BindableProperty<DrawingWrapPanel, double> ItemWidthProperty = Dimension(nameof(ItemWidth));
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.Zero)]
    public static readonly BindableProperty<DrawingWrapPanel, double> ItemHeightProperty = Dimension(nameof(ItemHeight));
    public static readonly BindableProperty<DrawingWrapPanel, double> ItemSpacingProperty = Dimension(nameof(ItemSpacing));
    public static readonly BindableProperty<DrawingWrapPanel, double> LineSpacingProperty = Dimension(nameof(LineSpacing));
    private static BindableProperty<DrawingWrapPanel, double> Dimension(string name) => BindableProperty<DrawingWrapPanel, double>.Create(name, 0d,
        validateValue: static (_, v) => DrawingRangeBase.Finite(v) && v >= 0, options: BindablePropertyOptions.AffectsMeasure);
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public double ItemWidth { get => GetValue(ItemWidthProperty); set => SetValue(ItemWidthProperty, value); }
    public double ItemHeight { get => GetValue(ItemHeightProperty); set => SetValue(ItemHeightProperty, value); }
    public double ItemSpacing { get => GetValue(ItemSpacingProperty); set => SetValue(ItemSpacingProperty, value); }
    public double LineSpacing { get => GetValue(LineSpacingProperty); set => SetValue(LineSpacingProperty, value); }
    /// <summary>Where each line's items sit along the line when it has room to spare (standard WrapPanel.ItemsAlignment).</summary>
    public static readonly BindableProperty<DrawingWrapPanel, WrapPanelItemsAlignment> ItemsAlignmentProperty =
        BindableProperty<DrawingWrapPanel, WrapPanelItemsAlignment>.Create(nameof(ItemsAlignment), WrapPanelItemsAlignment.Start,
            validateValue: static (_, v) => v is >= WrapPanelItemsAlignment.Start and <= WrapPanelItemsAlignment.End, options: BindablePropertyOptions.AffectsArrange);
    public WrapPanelItemsAlignment ItemsAlignment { get => GetValue(ItemsAlignmentProperty); set => SetValue(ItemsAlignmentProperty, value); }
    private Size Layout(Size constraint, bool arrange)
    {
        var horizontal = Orientation == Orientation.Horizontal;
        var limit = horizontal ? constraint.Width : constraint.Height;
        double main = 0, cross = 0, totalCross = 0, maxMain = 0; var count = 0;
        // Arrange places a line once it is complete, so ItemsAlignment can use the line's length.
        var line = arrange ? new List<(IDrawingElement Child, double Main, double Width, double Height)>() : null;
        void Flush()
        {
            if (line is null || line.Count == 0) return;
            var free = double.IsInfinity(limit) ? 0 : Math.Max(0, limit - main);
            var shift = ItemsAlignment switch { WrapPanelItemsAlignment.Center => free / 2, WrapPanelItemsAlignment.End => free, _ => 0 };
            foreach (var item in line)
                if (!item.Child.IsDisposed && ReferenceEquals(item.Child.VisualParent, this))
                    item.Child.Arrange(horizontal ? new Rect(item.Main + shift, totalCross, item.Width, item.Height) : new Rect(totalCross, item.Main + shift, item.Width, item.Height));
            line.Clear();
        }
        foreach (var child in Children.ToArray())
        {
            if (IsDisposed) break;
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, this)) continue;
            if (!arrange)
            {
                // Items take their natural size along the line (as in a horizontal Stack and the standard XAML
                // WrapPanel), so a stretch-aligned child does not fill the line. An item wider than a whole line is
                // measured at the line limit so its content can wrap instead of overflowing.
                var crossLimit = horizontal ? constraint.Height : constraint.Width;
                double MeasureWidth(double mainLimit) => horizontal ? (ItemWidth > 0 ? ItemWidth : mainLimit) : (ItemWidth > 0 ? ItemWidth : crossLimit);
                double MeasureHeight(double mainLimit) => horizontal ? (ItemHeight > 0 ? ItemHeight : crossLimit) : (ItemHeight > 0 ? ItemHeight : mainLimit);
                child.Measure(MeasureWidth(double.PositiveInfinity), MeasureHeight(double.PositiveInfinity));
                var natural = horizontal ? child.DesiredSize.Width : child.DesiredSize.Height;
                if (natural > limit && !double.IsInfinity(limit)) child.Measure(MeasureWidth(limit), MeasureHeight(limit));
            }
            var width = ItemWidth > 0 ? ItemWidth : child.DesiredSize.Width; var height = ItemHeight > 0 ? ItemHeight : child.DesiredSize.Height;
            var m = horizontal ? width : height; var c = horizontal ? height : width;
            if (count > 0 && main + ItemSpacing + m > limit)
            { Flush(); maxMain = Math.Max(maxMain, main); totalCross += cross + LineSpacing; main = cross = 0; count = 0; }
            if (count++ > 0) main += ItemSpacing;
            line?.Add((child, main, width, height));
            main += m; cross = Math.Max(cross, c);
        }
        Flush();
        maxMain = Math.Max(maxMain, main); totalCross += cross;
        return horizontal ? new Size(maxMain, totalCross) : new Size(totalCross, maxMain);
    }
    protected override Size MeasureOverride(Size constraint) => Layout(constraint, false);
    protected override void ArrangeOverride(Size size) => Layout(size, true);
}

/// <summary>Alignment of the items within each WrapPanel line (standard WrapPanelItemsAlignment).</summary>
public enum WrapPanelItemsAlignment { Start, Center, End }
