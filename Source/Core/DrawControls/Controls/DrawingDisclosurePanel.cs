using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Two-slot template layout: header first, content second. No appearance or state policy.</summary>
public class DrawingDisclosurePanel : DrawingPanel
{
    public static readonly BindableProperty<DrawingDisclosurePanel, ExpandDirection> ExpandDirectionProperty =
        BindableProperty<DrawingDisclosurePanel, ExpandDirection>.Create(nameof(ExpandDirection), ExpandDirection.Down,
            validateValue: static (_, value) => value is ExpandDirection.Down or ExpandDirection.Up or ExpandDirection.Left or ExpandDirection.Right,
            options: BindablePropertyOptions.AffectsMeasure);
    public ExpandDirection ExpandDirection { get => GetValue(ExpandDirectionProperty); set => SetValue(ExpandDirectionProperty, value); }
    private bool Horizontal => ExpandDirection is ExpandDirection.Left or ExpandDirection.Right;
    protected override Size MeasureOverride(Size constraint)
    {
        double main = 0, cross = 0;
        foreach (var child in Children)
        {
            if (!child.IsVisible || child.IsDisposed) continue;
            child.Measure(Horizontal ? double.PositiveInfinity : constraint.Width, Horizontal ? constraint.Height : double.PositiveInfinity);
            main += Horizontal ? child.DesiredSize.Width : child.DesiredSize.Height;
            cross = Math.Max(cross, Horizontal ? child.DesiredSize.Height : child.DesiredSize.Width);
        }
        return Horizontal ? new Size(Math.Min(main, constraint.Width), Math.Min(cross, constraint.Height)) :
            new Size(Math.Min(cross, constraint.Width), Math.Min(main, constraint.Height));
    }
    protected override void ArrangeOverride(Size size)
    {
        if (Children.Count == 0) return;
        var header = Children[0];
        var extent = Math.Min(Horizontal ? size.Width : size.Height, Horizontal ? header.DesiredSize.Width : header.DesiredSize.Height);
        var reverse = ExpandDirection is ExpandDirection.Up or ExpandDirection.Left;
        var rest = Math.Max(0, (Horizontal ? size.Width : size.Height) - extent);
        header.Arrange(Horizontal ? new Rect(reverse ? rest : 0, 0, extent, size.Height) : new Rect(0, reverse ? rest : 0, size.Width, extent));
        if (Children.Count > 1 && Children[1].IsVisible)
            Children[1].Arrange(Horizontal ? new Rect(reverse ? 0 : extent, 0, rest, size.Height) : new Rect(0, reverse ? 0 : extent, size.Width, rest));
    }
}
