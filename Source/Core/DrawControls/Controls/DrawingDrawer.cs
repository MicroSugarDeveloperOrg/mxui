using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDrawer : DrawingOverlayPopup, IDrawingDrawer
{
    public static readonly BindableProperty<DrawingDrawer, DrawerEdge> EdgeProperty =
        BindableProperty<DrawingDrawer, DrawerEdge>.Create(nameof(Edge), DrawerEdge.Right,
            validateValue: static (_, value) => value >= DrawerEdge.Left && value <= DrawerEdge.Bottom,
            propertyChanged: static (drawer, _, _) => drawer.UpdateResizeThumb(),
            options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsArrange); // Measure re-places an open drawer.
    public static readonly BindableProperty<DrawingDrawer, double> ExtentProperty =
        BindableProperty<DrawingDrawer, double>.Create(nameof(Extent), 378d,
            validateValue: static (_, value) => DrawingRangeBase.Positive(value), options: BindablePropertyOptions.AffectsMeasure,
            defaultBindingMode: BindingMode.TwoWay);
    public DrawerEdge Edge { get => GetValue(EdgeProperty); set => SetValue(EdgeProperty, value); }
    public double Extent { get => GetValue(ExtentProperty); set => SetValue(ExtentProperty, value); }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e) { base.OnApplyTemplate(e); AttachResizeThumb(e); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e) { DetachResizeThumb(); base.OnTemplateRemoving(e); }
    public override Rect PlaceInViewport(Size viewport, double stackOffset)
    {
        _viewportExtent = IsHorizontal ? viewport.Width : viewport.Height;
        var width = Edge is DrawerEdge.Left or DrawerEdge.Right ? Math.Min(Extent, viewport.Width) : viewport.Width;
        var height = Edge is DrawerEdge.Top or DrawerEdge.Bottom ? Math.Min(Extent, viewport.Height) : viewport.Height;
        Measure(width, height);
        return new Rect(Edge == DrawerEdge.Right ? viewport.Width - width : 0,
            Edge == DrawerEdge.Bottom ? viewport.Height - height : 0, width, height);
    }
}
