using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;
/// <summary>Optional theme decoration. Geometry and brushes can be replaced by an ordinary template.</summary>
public class DrawingTreeDataGridGridLinesPresenter : DrawingControl
{
    public static readonly BindableProperty<DrawingTreeDataGridGridLinesPresenter, DrawingTreeDataGridGridLinesVisibility> GridLinesVisibilityProperty = BindableProperty<DrawingTreeDataGridGridLinesPresenter, DrawingTreeDataGridGridLinesVisibility>.Create(nameof(GridLinesVisibility), DrawingTreeDataGridGridLinesVisibility.None, options: BindablePropertyOptions.AffectsRender);
    public DrawingTreeDataGridGridLinesVisibility GridLinesVisibility { get => GetValue(GridLinesVisibilityProperty); set => SetValue(GridLinesVisibilityProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridGridLinesPresenter, Brush?> LineBrushProperty = BindableProperty<DrawingTreeDataGridGridLinesPresenter, Brush?>.Create(nameof(LineBrush), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridGridLinesPresenter, double> LineThicknessProperty = BindableProperty<DrawingTreeDataGridGridLinesPresenter, double>.Create(nameof(LineThickness), 0d, validateValue: static (_, value) => value >= 0 && !double.IsNaN(value) && !double.IsInfinity(value), options: BindablePropertyOptions.AffectsRender);
    public double LineThickness { get => GetValue(LineThicknessProperty); set => SetValue(LineThicknessProperty, value); }

    protected override void OnDraw(IDrawingContext context)
    {
        if (LineBrush is not { } brush || LineThickness <= 0)
            return;
        var width = LayoutRect.Width;
        var height = LayoutRect.Height;
        var line = Math.Min(LineThickness, Math.Min(width, height));
        if ((GridLinesVisibility & DrawingTreeDataGridGridLinesVisibility.Horizontal) != 0)
            DrawingPaint.FillRectangle(context, new Rect(0, height - line, width, line), brush);
        if ((GridLinesVisibility & DrawingTreeDataGridGridLinesVisibility.Vertical) != 0)
            DrawingPaint.FillRectangle(context, new Rect(FlowDirection == DrawingFlowDirection.RightToLeft ? 0 : width - line, 0, line, height), brush);
    }
}
