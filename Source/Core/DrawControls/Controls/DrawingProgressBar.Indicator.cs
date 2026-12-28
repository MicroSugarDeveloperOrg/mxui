using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

// Standard ProgressBar PART_Indicator: an optional template element sized to the progress fraction of its container
// (Width when horizontal, Height when vertical). While indeterminate it is a 30% segment that moves with the bar's
// animation phase (translation RenderTransform). The drawn presenter path is unchanged when the part is absent.
[DrawingTemplatePart("PART_Indicator", typeof(DrawingElement), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingProgressBar
{
    private DrawingElement? _indicator;

    private void AttachIndicator(DrawingElement? indicator)
    {
        if (ReferenceEquals(indicator, _indicator)) return;
        if (_indicator is { IsDisposed: false } previous) previous.RenderTransform = DrawingTransform.Identity;
        _indicator = indicator;
        UpdateIndicator();
    }

    private void UpdateIndicator()
    {
        if (_indicator is not { IsDisposed: false } indicator || IsDisposed) return;
        var container = indicator.VisualParent?.LayoutRect ?? LayoutRect;
        var vertical = Orientation == Orientation.Vertical;
        var extent = Math.Max(0, vertical ? container.Height : container.Width);
        double length, offset = 0;
        if (IsIndeterminate) { length = extent * .3; offset = (IndeterminatePhase * 1.3 - .3) * extent; }
        else length = Math.Max(0, Math.Min(1, RangeFraction)) * extent;
        if (vertical) { if (indicator.Height != length) indicator.Height = length; }
        else if (indicator.Width != length) indicator.Width = length;
        var transform = offset == 0 ? DrawingTransform.Identity : vertical ? DrawingTransform.Translation(0, -offset) : DrawingTransform.Translation(offset, 0);
        if (!indicator.RenderTransform.Equals(transform)) indicator.RenderTransform = transform;
    }

    protected override void ArrangeOverride(Size size)
    {
        base.ArrangeOverride(size);
        UpdateIndicator();
    }
}
