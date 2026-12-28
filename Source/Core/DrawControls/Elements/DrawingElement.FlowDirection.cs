using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement : IDrawingFlowDirection
{
    public static readonly BindableProperty<DrawingElement, DrawingFlowDirection> FlowDirectionProperty =
        BindableProperty<DrawingElement, DrawingFlowDirection>.Create(nameof(FlowDirection), DrawingFlowDirection.LeftToRight,
            validateValue: static (_, value) => value is DrawingFlowDirection.LeftToRight or DrawingFlowDirection.RightToLeft,
            inherits: true, options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsRender);
    public DrawingFlowDirection FlowDirection { get => GetValue(FlowDirectionProperty); set => SetValue(FlowDirectionProperty, value); }
    private double _arrangedFlowParentWidth;
    private DrawingFlowDirection _arrangedParentFlow;
    private bool IsArrangeFlowCurrent => _arrangedParentFlow == ((VisualParent as IDrawingFlowDirection)?.FlowDirection ?? DrawingFlowDirection.LeftToRight) &&
        _arrangedFlowParentWidth == (DrawingFlowLayout.IsRightToLeft(VisualParent) ? VisualParent!.LayoutRect.Width : 0);
    private Rect ResolveArrangeLayout(Rect logicalSlot)
    {
        _arrangedParentFlow = (VisualParent as IDrawingFlowDirection)?.FlowDirection ?? DrawingFlowDirection.LeftToRight;
        _arrangedFlowParentWidth = DrawingFlowLayout.IsRightToLeft(VisualParent) ? VisualParent!.LayoutRect.Width : 0;
        var margin = FlowDirection == DrawingFlowDirection.RightToLeft ? new Thickness(Margin.Right, Margin.Top, Margin.Left, Margin.Bottom) : Margin;
        var layout = ResolveLayout(DrawingFlowLayout.ConvertSlot(VisualParent, logicalSlot).Deflate(margin));
        return _roundsLayout ? RoundLayoutRect(layout) : layout;
    }
}
