using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Linear layout in logical pixels. Children are measured unbounded on the stacking axis.
/// Child ink may overflow unless ClipToBounds is explicitly enabled; children are never proportionally shrunk.</summary>
public partial class DrawingStack : DrawingPanel, IDrawingStack
{
    static DrawingStack() => ClipToBoundsProperty.OverrideMetadata<DrawingStack, bool>(false);
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingStack);
    public override Type? ChildClipStateOwner => typeof(DrawingStack);
    public DrawingStack() { }
    protected DrawingStack(DrawingChildRelationship relationships) : base(relationships) { }
    public static readonly BindableProperty<DrawingStack, Orientation> OrientationProperty =
        BindableProperty<DrawingStack, Orientation>.Create(nameof(Orientation), defaultValue: Orientation.Vertical,
            validateValue: (_, value) => value == Orientation.Vertical || value == Orientation.Horizontal,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStack, double> SpacingProperty =
        BindableProperty<DrawingStack, double>.Create(nameof(Spacing), defaultValue: 0d,
            validateValue: (_, value) => !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0,
            options: BindablePropertyOptions.AffectsMeasure);
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
    private void ValidateLayout()
    {
        if (Orientation != Orientation.Vertical && Orientation != Orientation.Horizontal)
            throw new ArgumentOutOfRangeException(nameof(Orientation));
        if (double.IsNaN(Spacing) || double.IsInfinity(Spacing) || Spacing < 0)
            throw new ArgumentOutOfRangeException(nameof(Spacing));
    }
    private Size MeasureChildren(Size constraint)
    {
        ValidateLayout();
        var horizontal = Orientation == Orientation.Horizontal;
        double main = 0, cross = 0; var count = 0;
        foreach (var child in DrawingElementCollection.SnapshotOf(Children))
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, this)) continue;
            child.Measure(horizontal ? double.PositiveInfinity : constraint.Width,
                horizontal ? constraint.Height : double.PositiveInfinity);
            main += (count++ == 0 ? 0 : Spacing) + (horizontal ? child.DesiredSize.Width : child.DesiredSize.Height);
            cross = Math.Max(cross, horizontal ? child.DesiredSize.Height : child.DesiredSize.Width);
        }
        if (double.IsInfinity(main) || double.IsNaN(main) || double.IsInfinity(cross) || double.IsNaN(cross))
            throw new InvalidOperationException("DrawingStack requires finite child desired sizes and total extent.");
        return horizontal ? new Size(main, cross) : new Size(cross, main);
    }
    protected override Size MeasureOverride(Size constraint)
    {
        var desired = MeasureChildren(constraint);
        return new Size(Math.Min(constraint.Width, Width > 0 ? Width : desired.Width),
            Math.Min(constraint.Height, Height > 0 ? Height : desired.Height));
    }
    protected override void ArrangeOverride(Size size)
    {
        MeasureChildren(size);
        var horizontal = Orientation == Orientation.Horizontal;
        double offset = 0; var count = 0;
        foreach (var child in DrawingElementCollection.SnapshotOf(Children))
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, this)) continue;
            if (count++ > 0) offset += Spacing;
            var extent = horizontal ? child.DesiredSize.Width : child.DesiredSize.Height;
            child.Arrange(horizontal ? new Rect(offset, 0, extent, size.Height) : new Rect(0, offset, size.Width, extent));
            offset += extent;
        }
        if (_snapPointsChanged is not null) NotifySnapPointsChanged(horizontal, count, offset);
    }
}
