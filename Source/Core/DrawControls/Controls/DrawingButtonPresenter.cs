using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional visual part for a button template; input remains on its templated owner.</summary>
public sealed class DrawingButtonPresenter : DrawingContentPresenter
{
    static DrawingButtonPresenter() => RecognizesAccessKeyProperty.OverrideMetadata<DrawingButtonPresenter, bool>(true);
    protected override bool UsesDirectText => true;
    public DrawingButtonPresenter() => IsHitTestVisible = false;

    protected override Size MeasureOverride(Size constraint)
    {
        var size = base.MeasureOverride(constraint);
        if (PresentedContent is null && (Owner ?? TemplatedParent) is DrawingButton button && button.Content is string)
            return new Size(Math.Min(constraint.Width, Math.Max(size.Width, button.MeasuredTextSize.Width + button.Padding.Horizontal + button.BorderThickness.Horizontal)),
                Math.Min(constraint.Height, Math.Max(size.Height, button.MeasuredTextSize.Height + button.Padding.Vertical + button.BorderThickness.Vertical)));
        return size;
    }

    protected override void OnDraw(IDrawingContext context)
    {
        if ((Owner ?? TemplatedParent) is DrawingButton button) button.DrawTemplateContent(context, PresentedContent is null);
    }
}
