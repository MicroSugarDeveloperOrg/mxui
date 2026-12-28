using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;
public static class DropdownAssist
{
    public static readonly BindableProperty<DrawingMenuFlyout, bool> ShowArrowProperty = BindableProperty<DrawingMenuFlyout, bool>.CreateAttached("ShowArrow", false, options: BindablePropertyOptions.AffectsRender);
    public static bool GetShowArrow(DrawingMenuFlyout owner) => owner.GetValue(ShowArrowProperty);
    public static void SetShowArrow(DrawingMenuFlyout owner, bool value) => owner.SetValue(ShowArrowProperty, value);
}
public sealed class AntDesignDropdownArrow : DrawingControl
{
    private DrawingMenuFlyout? _owner; private readonly object _appearance = new();
    protected override bool DrawOwnBackground => false;
    public AntDesignDropdownArrow() { IsHitTestVisible = false; Unloaded += (_, _) => Disconnect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        var owner = VisualRoot is null ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingMenuFlyout;
        if (ReferenceEquals(owner, _owner)) return;
        Disconnect(); _owner = owner; if (owner is not null) { owner.PropertyChanged += Changed; Update(); }
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) { Update(); InvalidateVisual(); }
    private void Update()
    {
        if (_owner is not { IsDisposed: false } owner) return;
        var arrow=DropdownAssist.GetShowArrow(owner);
        owner.SetValueFromProvider(DrawingMenuFlyout.PlacementGapProperty, arrow ? 12d : 4d, BindableValuePriority.ThemeTrigger, _appearance);
        owner.SetValueFromProvider(DrawingPopup.NativeSurfacePaddingProperty, arrow ? new Thickness(10) : default, BindableValuePriority.ThemeTrigger, _appearance);
    }
    protected override void ArrangeOverride(Size size) { base.ArrangeOverride(size); LocalInkBounds = new Rect(-10, -10, size.Width + 20, size.Height + 20); }
    protected override void OnDraw(IDrawingContext context)
    {
        if (_owner is not { } owner || !DropdownAssist.GetShowArrow(owner) || owner.Background is not { } brush) return;
        var a = owner.AnchorPoint; var side = (int)owner.ActualPlacement / 3;
        var n = side switch { 0 => new Point(0, 1), 1 => new Point(0, -1), 2 => new Point(1, 0), _ => new Point(-1, 0) };
        var t = new Point(-n.Y, n.X);
        Point P(double along, double normal) => new(a.X + t.X * along + n.X * normal, a.Y + t.Y * along + n.Y * normal);
        var p = P(-8, -.5); var path = new DrawingPathBuilder().MoveTo(p.X, p.Y);
        void Curve(double x1, double y1, double x2, double y2, double x3, double y3) { var b = P(x1, y1); var c = P(x2, y2); var d = P(x3, y3); path.CubicTo(b.X, b.Y, c.X, c.Y, d.X, d.Y); }
        Curve(-5, 0, -2, 6, -.7, 7.3); Curve(-.3, 8, .3, 8, .7, 7.3); Curve(2, 6, 5, 0, 8, -.5);
        var shape = path.Close().Build();
        if (brush is SolidColorBrush solid) context.FillPath(shape, solid.Color); else if (context is IBrushDrawingContext brushes) brushes.FillPath(shape, LocalInkBounds ?? new Rect(0,0,LayoutRect.Width,LayoutRect.Height), brush);
    }
    private void Disconnect() { if (_owner is not null) { _owner.PropertyChanged -= Changed; if (!_owner.IsDisposed) { _owner.ClearValueFromProvider(DrawingMenuFlyout.PlacementGapProperty, _appearance); _owner.ClearValueFromProvider(DrawingPopup.NativeSurfacePaddingProperty, _appearance); } } _owner = null; }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
