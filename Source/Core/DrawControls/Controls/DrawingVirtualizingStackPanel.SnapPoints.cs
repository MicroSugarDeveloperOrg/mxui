using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard VirtualizingStackPanel snap points (IScrollSnapPointsInfo) along the panel's stacking axis (its Orientation):
// each item's near edge, center or far edge from the owning items control's latest layout context, so unrealized items
// snap too. With Are{Axis}SnapPointsRegular the first item's extent plus Spacing is the interval. The cross axis has
// no points. The axis's SnapPointsChanged is raised after a layout that changed the item count or total extent, only
// while observed. Layout contexts are in main-axis terms (y along the stacking axis), whatever the orientation.
public partial class DrawingVirtualizingStackPanel : IDrawingScrollSnapPointsInfo
{
    public static readonly BindableProperty<DrawingVirtualizingStackPanel, bool> AreHorizontalSnapPointsRegularProperty =
        BindableProperty<DrawingVirtualizingStackPanel, bool>.Create(nameof(AreHorizontalSnapPointsRegular), false);
    public static readonly BindableProperty<DrawingVirtualizingStackPanel, bool> AreVerticalSnapPointsRegularProperty =
        BindableProperty<DrawingVirtualizingStackPanel, bool>.Create(nameof(AreVerticalSnapPointsRegular), false);
    /// <summary>Horizontal snap points are evenly spaced (horizontal panels; by the first item's extent plus Spacing).</summary>
    public bool AreHorizontalSnapPointsRegular { get => GetValue(AreHorizontalSnapPointsRegularProperty); set => SetValue(AreHorizontalSnapPointsRegularProperty, value); }
    /// <summary>Vertical snap points are evenly spaced (vertical panels; by the first item's extent plus Spacing).</summary>
    public bool AreVerticalSnapPointsRegular { get => GetValue(AreVerticalSnapPointsRegularProperty); set => SetValue(AreVerticalSnapPointsRegularProperty, value); }
    public event EventHandler? HorizontalSnapPointsChanged;
    public event EventHandler? VerticalSnapPointsChanged;

    private DrawingItemsLayoutContext? _snapContext;
    private (int Count, double Extent) _snapShape = (-1, double.NaN);
    private Orientation SnapAxis => IsHorizontalStack ? Orientation.Horizontal : Orientation.Vertical;

    private void ObserveSnapContext(DrawingItemsLayoutContext context, double extent)
    {
        _snapContext = context;
        var shape = (context.ItemCount, extent);
        if (shape == _snapShape) return;
        var first = _snapShape.Count < 0; _snapShape = shape;
        if (first) return;
        if (SnapAxis == Orientation.Horizontal) HorizontalSnapPointsChanged?.Invoke(this, EventArgs.Empty);
        else VerticalSnapPointsChanged?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<double> GetIrregularSnapPoints(Orientation orientation, SnapPointsAlignment alignment)
    {
        if (orientation != SnapAxis || _snapContext is not { ItemCount: > 0 } context) return Array.Empty<double>();
        var points = new double[context.ItemCount];
        for (var i = 0; i < points.Length; i++) points[i] = Edge(GetItemBounds(context, i), alignment);
        return points;
    }

    public double GetRegularSnapPoints(Orientation orientation, SnapPointsAlignment alignment, out double offset)
    {
        offset = 0;
        if (orientation != SnapAxis || _snapContext is not { ItemCount: > 0 } context) return 0;
        var first = GetItemBounds(context, 0);
        offset = Edge(first, alignment);
        return first.Height + Spacing;
    }

    // Main-axis edges of a layout-context rectangle.
    private static double Edge(Rect bounds, SnapPointsAlignment alignment) => alignment switch
    {
        SnapPointsAlignment.Center => bounds.Top + bounds.Height / 2,
        SnapPointsAlignment.Far => bounds.Bottom,
        _ => bounds.Top
    };
}
