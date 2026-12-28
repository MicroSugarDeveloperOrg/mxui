namespace MicroSugar.Mxui.DrawControls;

/// <summary>Template layout for two end buttons and a central track. Fixed gutters keep thumb travel stable during reveal.</summary>
public class DrawingScrollBarLayout : DrawingControl, IDrawingContainer
{
    public DrawingElementCollection Children { get; }
    IDrawingElementCollection IDrawingContainer.Children => Children;
    public DrawingScrollBarLayout() => Children = new DrawingElementCollection(this, DrawingChildRelationship.VisualAndLogical);
    protected override bool DrawOwnBackground => false;
    private DrawingScrollBar? Owner => DrawingTree.GetTemplateOwner(this) as DrawingScrollBar;
    protected override Size MeasureOverride(Size constraint)
    {
        foreach (var child in Children) child.Measure(constraint.Width, constraint.Height);
        return new Size(double.IsInfinity(constraint.Width) ? 80 : constraint.Width,
            double.IsInfinity(constraint.Height) ? 80 : constraint.Height);
    }
    protected override void ArrangeOverride(Size size)
    {
        var vertical = Owner?.Orientation == Orientation.Vertical;
        var length = vertical ? size.Height : size.Width;
        var cross = vertical ? size.Width : size.Height;
        // Each end button has a square slot; very short bars still retain a track.
        var gutter = Math.Min(cross, length / 3);
        var decrease = Owner?.TemplateNameScope?.Find<DrawingRepeatButton>("PART_DecreaseButton");
        var increase = Owner?.TemplateNameScope?.Find<DrawingRepeatButton>("PART_IncreaseButton");
        var leading = decrease is not null && Children.Contains(decrease) ? gutter : 0;
        var trailing = increase is not null && Children.Contains(increase) ? gutter : 0;
        foreach (var child in Children)
        {
            var start = ReferenceEquals(child, decrease) ? 0 : ReferenceEquals(child, increase) ? length - trailing : leading;
            var extent = ReferenceEquals(child, decrease) ? leading : ReferenceEquals(child, increase) ? trailing : Math.Max(0, length - leading - trailing);
            child.Arrange(vertical ? new Rect(0, start, cross, extent) : new Rect(start, 0, extent, cross));
        }
    }
}
