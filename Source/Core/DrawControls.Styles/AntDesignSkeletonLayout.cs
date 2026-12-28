namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Overlapping natural-size placeholder/content slots without star-grid width expansion.</summary>
public sealed class AntDesignSkeletonLayout : DrawingPanel
{
    protected override Size MeasureOverride(Size constraint)
    {
        var width = 0d; var height = 0d;
        foreach (var child in Children)
        {
            if (!child.IsVisible || child.IsDisposed) continue;
            child.Measure(constraint.Width, constraint.Height);
            width = Math.Max(width, child.DesiredSize.Width); height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(Math.Min(constraint.Width, width), Math.Min(constraint.Height, height));
    }
    protected override void ArrangeOverride(Size size)
    { foreach (var child in Children) if (child.IsVisible && !child.IsDisposed) child.Arrange(new Rect(0, 0, size.Width, size.Height)); }
}
