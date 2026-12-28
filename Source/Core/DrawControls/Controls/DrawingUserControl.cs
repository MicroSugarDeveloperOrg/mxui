namespace MicroSugar.Mxui.DrawControls;

/// <summary>A handler-free drawing page whose single borrowed content root is laid out automatically.
/// Put multiple controls inside a Stack/Grid/Panel root. Custom layout may override both layout methods;
/// unlike DrawingPanel, the default page layout does not interpret child rectangles as absolute positions.</summary>
public class DrawingUserControl : DrawingPanel
{
    protected override Size MeasureOverride(Size constraint)
    {
        var root = GetContentRoot();
        if (root is null || !root.IsVisible) return default;
        root.Measure(ContentConstraint(constraint.Width, Width, MinWidth, MaxWidth),
            ContentConstraint(constraint.Height, Height, MinHeight, MaxHeight));
        // Measurement callbacks can replace/detach/dispose the borrowed root. The collection's
        // invalidation schedules a fresh pass; do not publish the retired root's desired size.
        return !root.IsDisposed && root.IsVisible && ReferenceEquals(root.VisualParent, this) ? root.DesiredSize : default;
    }

    protected override void ArrangeOverride(Size size)
    {
        var root = GetContentRoot();
        if (root is { IsVisible: true }) root.Arrange(new Rect(size));
    }

    private IDrawingElement? GetContentRoot()
    {
        var roots = Children.GetSnapshot();
        if (roots.Length > 1)
            throw new InvalidOperationException("Default DrawingUserControl layout requires a single content root. Put children inside a DrawingStack/DrawingGrid/DrawingPanel, or override both layout methods.");
        return roots.Length == 1 && !roots[0].IsDisposed && ReferenceEquals(roots[0].VisualParent, this) ? roots[0] : null;
    }

    private static double ContentConstraint(double available, double specified, double minimum, double maximum)
    {
        var value = IsExplicitLayoutLength(specified) ? Math.Min(available, specified) : available;
        return Math.Max(minimum, IsExplicitLayoutLength(maximum) ? Math.Min(value, maximum) : value);
    }
}
