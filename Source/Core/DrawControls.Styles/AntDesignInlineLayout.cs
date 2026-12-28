namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Intrinsic inline template size, with overlapping chrome and focus visuals arranged to the final owner slot.</summary>
public sealed class AntDesignInlineLayout : DrawingPanel, IDrawingInputPolicyTracking
{
    public Type InputPolicyStateOwner => typeof(AntDesignInlineLayout);
    protected override Size MeasureOverride(Size constraint)
    {
        double width = 0, height = 0;
        foreach (var child in Children)
        {
            child.Measure(double.PositiveInfinity, constraint.Height);
            width = Math.Max(width, child.DesiredSize.Width); height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(Math.Min(constraint.Width, width), Math.Min(constraint.Height, height));
    }
    protected override void ArrangeOverride(Size size)
    { foreach (var child in Children) child.Arrange(new Rect(0, 0, size.Width, size.Height)); }
}
