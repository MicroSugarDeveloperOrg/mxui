using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Standard XAML ReversibleStackPanel: a stack that can arrange its children in reverse order.</summary>
public class DrawingReversibleStackPanel : DrawingStack
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingReversibleStackPanel);
    public override Type? ChildClipStateOwner => typeof(DrawingReversibleStackPanel);
    public static readonly BindableProperty<DrawingReversibleStackPanel, bool> ReverseOrderProperty =
        BindableProperty<DrawingReversibleStackPanel, bool>.Create(nameof(ReverseOrder), false, options: BindablePropertyOptions.AffectsArrange);
    public bool ReverseOrder { get => GetValue(ReverseOrderProperty); set => SetValue(ReverseOrderProperty, value); }
    protected override void ArrangeOverride(Size size)
    {
        if (!ReverseOrder) { base.ArrangeOverride(size); return; }
        var horizontal = Orientation == Orientation.Horizontal;
        double offset = 0; var count = 0;
        foreach (var child in Enumerable.Reverse(DrawingElementCollection.SnapshotOf(Children)))
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, this)) continue;
            if (count++ > 0) offset += Spacing;
            var extent = horizontal ? child.DesiredSize.Width : child.DesiredSize.Height;
            child.Arrange(horizontal ? new Rect(offset, 0, extent, size.Height) : new Rect(0, offset, size.Width, extent));
            offset += extent;
        }
    }
}
