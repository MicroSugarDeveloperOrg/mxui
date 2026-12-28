using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Ordered edge layout; the final visible child optionally fills the remaining slot.</summary>
public class DrawingDockPanel : DrawingPanel, IDrawingDockPanel
{
    static DrawingDockPanel() => ClipToBoundsProperty.OverrideMetadata<DrawingDockPanel, bool>(false);
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingDockPanel);
    public override Type? ChildClipStateOwner => typeof(DrawingDockPanel);
    public static readonly BindableProperty<DrawingDockPanel, bool> LastChildFillProperty =
        BindableProperty<DrawingDockPanel, bool>.Create(nameof(LastChildFill), true, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingElement, Dock> DockProperty =
        BindableProperty<DrawingElement, Dock>.CreateAttached("Dock", Dock.Left,
            validateValue: static (_, value) => value is Dock.Left or Dock.Top or Dock.Right or Dock.Bottom,
            propertyChanged: static (child, _, _) => child.VisualParent?.InvalidateMeasure());
    public bool LastChildFill { get => GetValue(LastChildFillProperty); set => SetValue(LastChildFillProperty, value); }
    public static readonly BindableProperty<DrawingDockPanel, double> HorizontalSpacingProperty =
        BindableProperty<DrawingDockPanel, double>.Create(nameof(HorizontalSpacing), 0d, validateValue: static (_, v) => v >= 0 && !double.IsInfinity(v), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingDockPanel, double> VerticalSpacingProperty =
        BindableProperty<DrawingDockPanel, double>.Create(nameof(VerticalSpacing), 0d, validateValue: static (_, v) => v >= 0 && !double.IsInfinity(v), options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Gap after each left / right docked child that is followed by another child (standard DockPanel.HorizontalSpacing).</summary>
    public double HorizontalSpacing { get => GetValue(HorizontalSpacingProperty); set => SetValue(HorizontalSpacingProperty, value); }
    /// <summary>Gap after each top / bottom docked child that is followed by another child.</summary>
    public double VerticalSpacing { get => GetValue(VerticalSpacingProperty); set => SetValue(VerticalSpacingProperty, value); }
    public static Dock GetDock(DrawingElement child) => child.GetValue(DockProperty);
    public static void SetDock(DrawingElement child, Dock value) => child.SetValue(DockProperty, value);
    private static Dock Edge(IDrawingElement child) => child is DrawingElement element ? GetDock(element) : Dock.Left;
    protected override Size MeasureOverride(Size constraint)
    {
        double usedWidth = 0, usedHeight = 0, width = 0, height = 0;
        var visible = Children.Where(child => !child.IsDisposed && child.IsVisible && ReferenceEquals(child.VisualParent, this)).ToArray();
        for (var i = 0; i < visible.Length; i++)
        {
            if (IsDisposed) break;
            var child = visible[i];
            if (child.IsDisposed || !ReferenceEquals(child.VisualParent, this)) continue;
            child.Measure(Math.Max(0, constraint.Width - usedWidth), Math.Max(0, constraint.Height - usedHeight));
            var followed = i < visible.Length - 1;
            if (Edge(child) is Dock.Left or Dock.Right)
            { usedWidth += child.DesiredSize.Width + (followed ? HorizontalSpacing : 0); height = Math.Max(height, usedHeight + child.DesiredSize.Height); }
            else { usedHeight += child.DesiredSize.Height + (followed ? VerticalSpacing : 0); width = Math.Max(width, usedWidth + child.DesiredSize.Width); }
        }
        return new Size(Math.Max(width, usedWidth), Math.Max(height, usedHeight));
    }
    protected override void ArrangeOverride(Size size)
    {
        var children = Children.Where(c => c.IsVisible && !c.IsDisposed).ToArray();
        double x = 0, y = 0, width = size.Width, height = size.Height;
        for (var i = 0; i < children.Length && !IsDisposed; i++)
        {
            var child = children[i];
            if (!ReferenceEquals(child.VisualParent, this) || child.IsDisposed) continue;
            if (LastChildFill && i == children.Length - 1) { child.Arrange(new Rect(x, y, width, height)); break; }
            var edge = Edge(child);
            var w = edge is Dock.Left or Dock.Right ? Math.Min(width, child.DesiredSize.Width) : width;
            var h = edge is Dock.Top or Dock.Bottom ? Math.Min(height, child.DesiredSize.Height) : height;
            child.Arrange(new Rect(edge == Dock.Right ? x + width - w : x, edge == Dock.Bottom ? y + height - h : y, w, h));
            var followed = i < children.Length - 1;
            if (edge is Dock.Left or Dock.Right)
            { var step = Math.Min(width, w + (followed ? HorizontalSpacing : 0)); if (edge == Dock.Left) x += step; width -= step; }
            else { var step = Math.Min(height, h + (followed ? VerticalSpacing : 0)); if (edge == Dock.Top) y += step; height -= step; }
        }
    }
}
