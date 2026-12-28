using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Standard XAML RelativePanel: children are placed relative to the panel or to siblings with attached properties
/// (<c>Below="title"</c>, <c>RightOf="icon"</c>, <c>AlignRightWithPanel="True"</c>, …). A reference is a sibling's
/// x:Name or the element itself. A child constrained on both sides of an axis gets the space between them (its own
/// alignment applies inside it); a child with no constraint on an axis sits at the panel's start. Circular references
/// throw.
/// </summary>
public class DrawingRelativePanel : DrawingPanel
{
    static DrawingRelativePanel() => ClipToBoundsProperty.OverrideMetadata<DrawingRelativePanel, bool>(false);
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingRelativePanel);
    public override Type? ChildClipStateOwner => typeof(DrawingRelativePanel);

    private static BindableProperty<DrawingElement, object?> Reference(string name) =>
        BindableProperty<DrawingElement, object?>.CreateAttached(name, null, propertyChanged: static (child, _, _) => child.VisualParent?.InvalidateMeasure());
    private static BindableProperty<DrawingElement, bool> Flag(string name) =>
        BindableProperty<DrawingElement, bool>.CreateAttached(name, false, propertyChanged: static (child, _, _) => child.VisualParent?.InvalidateMeasure());

    public static readonly BindableProperty<DrawingElement, object?> AboveProperty = Reference("Above");
    public static readonly BindableProperty<DrawingElement, object?> BelowProperty = Reference("Below");
    public static readonly BindableProperty<DrawingElement, object?> LeftOfProperty = Reference("LeftOf");
    public static readonly BindableProperty<DrawingElement, object?> RightOfProperty = Reference("RightOf");
    public static readonly BindableProperty<DrawingElement, object?> AlignLeftWithProperty = Reference("AlignLeftWith");
    public static readonly BindableProperty<DrawingElement, object?> AlignRightWithProperty = Reference("AlignRightWith");
    public static readonly BindableProperty<DrawingElement, object?> AlignTopWithProperty = Reference("AlignTopWith");
    public static readonly BindableProperty<DrawingElement, object?> AlignBottomWithProperty = Reference("AlignBottomWith");
    public static readonly BindableProperty<DrawingElement, object?> AlignHorizontalCenterWithProperty = Reference("AlignHorizontalCenterWith");
    public static readonly BindableProperty<DrawingElement, object?> AlignVerticalCenterWithProperty = Reference("AlignVerticalCenterWith");
    public static readonly BindableProperty<DrawingElement, bool> AlignLeftWithPanelProperty = Flag("AlignLeftWithPanel");
    public static readonly BindableProperty<DrawingElement, bool> AlignRightWithPanelProperty = Flag("AlignRightWithPanel");
    public static readonly BindableProperty<DrawingElement, bool> AlignTopWithPanelProperty = Flag("AlignTopWithPanel");
    public static readonly BindableProperty<DrawingElement, bool> AlignBottomWithPanelProperty = Flag("AlignBottomWithPanel");
    public static readonly BindableProperty<DrawingElement, bool> AlignHorizontalCenterWithPanelProperty = Flag("AlignHorizontalCenterWithPanel");
    public static readonly BindableProperty<DrawingElement, bool> AlignVerticalCenterWithPanelProperty = Flag("AlignVerticalCenterWithPanel");

    public static object? GetAbove(DrawingElement e) => e.GetValue(AboveProperty); public static void SetAbove(DrawingElement e, object? v) => e.SetValue(AboveProperty, v);
    public static object? GetBelow(DrawingElement e) => e.GetValue(BelowProperty); public static void SetBelow(DrawingElement e, object? v) => e.SetValue(BelowProperty, v);
    public static object? GetLeftOf(DrawingElement e) => e.GetValue(LeftOfProperty); public static void SetLeftOf(DrawingElement e, object? v) => e.SetValue(LeftOfProperty, v);
    public static object? GetRightOf(DrawingElement e) => e.GetValue(RightOfProperty); public static void SetRightOf(DrawingElement e, object? v) => e.SetValue(RightOfProperty, v);
    public static object? GetAlignLeftWith(DrawingElement e) => e.GetValue(AlignLeftWithProperty); public static void SetAlignLeftWith(DrawingElement e, object? v) => e.SetValue(AlignLeftWithProperty, v);
    public static object? GetAlignRightWith(DrawingElement e) => e.GetValue(AlignRightWithProperty); public static void SetAlignRightWith(DrawingElement e, object? v) => e.SetValue(AlignRightWithProperty, v);
    public static object? GetAlignTopWith(DrawingElement e) => e.GetValue(AlignTopWithProperty); public static void SetAlignTopWith(DrawingElement e, object? v) => e.SetValue(AlignTopWithProperty, v);
    public static object? GetAlignBottomWith(DrawingElement e) => e.GetValue(AlignBottomWithProperty); public static void SetAlignBottomWith(DrawingElement e, object? v) => e.SetValue(AlignBottomWithProperty, v);
    public static object? GetAlignHorizontalCenterWith(DrawingElement e) => e.GetValue(AlignHorizontalCenterWithProperty); public static void SetAlignHorizontalCenterWith(DrawingElement e, object? v) => e.SetValue(AlignHorizontalCenterWithProperty, v);
    public static object? GetAlignVerticalCenterWith(DrawingElement e) => e.GetValue(AlignVerticalCenterWithProperty); public static void SetAlignVerticalCenterWith(DrawingElement e, object? v) => e.SetValue(AlignVerticalCenterWithProperty, v);
    public static bool GetAlignLeftWithPanel(DrawingElement e) => e.GetValue(AlignLeftWithPanelProperty); public static void SetAlignLeftWithPanel(DrawingElement e, bool v) => e.SetValue(AlignLeftWithPanelProperty, v);
    public static bool GetAlignRightWithPanel(DrawingElement e) => e.GetValue(AlignRightWithPanelProperty); public static void SetAlignRightWithPanel(DrawingElement e, bool v) => e.SetValue(AlignRightWithPanelProperty, v);
    public static bool GetAlignTopWithPanel(DrawingElement e) => e.GetValue(AlignTopWithPanelProperty); public static void SetAlignTopWithPanel(DrawingElement e, bool v) => e.SetValue(AlignTopWithPanelProperty, v);
    public static bool GetAlignBottomWithPanel(DrawingElement e) => e.GetValue(AlignBottomWithPanelProperty); public static void SetAlignBottomWithPanel(DrawingElement e, bool v) => e.SetValue(AlignBottomWithPanelProperty, v);
    public static bool GetAlignHorizontalCenterWithPanel(DrawingElement e) => e.GetValue(AlignHorizontalCenterWithPanelProperty); public static void SetAlignHorizontalCenterWithPanel(DrawingElement e, bool v) => e.SetValue(AlignHorizontalCenterWithPanelProperty, v);
    public static bool GetAlignVerticalCenterWithPanel(DrawingElement e) => e.GetValue(AlignVerticalCenterWithPanelProperty); public static void SetAlignVerticalCenterWithPanel(DrawingElement e, bool v) => e.SetValue(AlignVerticalCenterWithPanelProperty, v);

    private Dictionary<IDrawingElement, Rect>? _arranged;

    protected override Size MeasureOverride(Size constraint)
    {
        foreach (var child in Live()) child.Measure(constraint.Width, constraint.Height);
        var width = double.IsInfinity(constraint.Width) ? 0 : constraint.Width;
        var height = double.IsInfinity(constraint.Height) ? 0 : constraint.Height;
        var rects = Solve(new Size(width, height));
        double right = 0, bottom = 0;
        foreach (var pair in rects)
        {
            right = Math.Max(right, Math.Max(pair.Value.Right, pair.Key.DesiredSize.Width));
            bottom = Math.Max(bottom, Math.Max(pair.Value.Bottom, pair.Key.DesiredSize.Height));
        }
        return new Size(double.IsInfinity(constraint.Width) ? right : Math.Min(right, constraint.Width),
            double.IsInfinity(constraint.Height) ? bottom : Math.Min(bottom, constraint.Height));
    }

    protected override void ArrangeOverride(Size size)
    {
        _arranged = Solve(size);
        foreach (var pair in _arranged) if (!IsDisposed && !pair.Key.IsDisposed) pair.Key.Arrange(pair.Value);
    }

    private IDrawingElement[] Live() => Children.Where(c => !c.IsDisposed && c.IsVisible && ReferenceEquals(c.VisualParent, this)).ToArray();

    private IDrawingElement? Resolve(object? reference, IDrawingElement[] siblings) => reference switch
    {
        null => null,
        IDrawingElement element => siblings.Contains(element) ? element : null,
        string name when name.Length > 0 => DrawingTree.FindName(this, name) is { } found && siblings.Contains(found) ? found : null,
        _ => null,
    };

    private Dictionary<IDrawingElement, Rect> Solve(Size size)
    {
        var children = Live();
        var result = new Dictionary<IDrawingElement, Rect>();
        var visiting = new HashSet<IDrawingElement>();
        Rect Place(IDrawingElement child)
        {
            if (result.TryGetValue(child, out var done)) return done;
            if (!visiting.Add(child)) throw new InvalidOperationException("RelativePanel children reference each other in a cycle.");
            var e = child as DrawingElement;
            Rect? Of(BindableProperty<DrawingElement, object?> property) =>
                e is not null && Resolve(e.GetValue(property), children) is { } target && !ReferenceEquals(target, child) ? Place(target) : null;
            bool Flag(BindableProperty<DrawingElement, bool> property) => e?.GetValue(property) == true;
            var desired = child.DesiredSize;

            double? left = Flag(AlignLeftWithPanelProperty) ? 0 : Of(AlignLeftWithProperty)?.Left ?? Of(RightOfProperty)?.Right;
            double? right = Flag(AlignRightWithPanelProperty) ? size.Width : Of(AlignRightWithProperty)?.Right ?? Of(LeftOfProperty)?.Left;
            double? centerX = Flag(AlignHorizontalCenterWithPanelProperty) ? size.Width / 2 : Of(AlignHorizontalCenterWithProperty) is { } h ? h.X + h.Width / 2 : null;
            double? top = Flag(AlignTopWithPanelProperty) ? 0 : Of(AlignTopWithProperty)?.Top ?? Of(BelowProperty)?.Bottom;
            double? bottom = Flag(AlignBottomWithPanelProperty) ? size.Height : Of(AlignBottomWithProperty)?.Bottom ?? Of(AboveProperty)?.Top;
            double? centerY = Flag(AlignVerticalCenterWithPanelProperty) ? size.Height / 2 : Of(AlignVerticalCenterWithProperty) is { } v ? v.Y + v.Height / 2 : null;

            static (double Start, double Length) Axis(double? start, double? end, double? center, double desired) =>
                start is { } s && end is { } t ? (s, Math.Max(0, t - s))
                : start is { } a ? (a, desired)
                : end is { } b ? (b - desired, desired)
                : center is { } c ? (c - desired / 2, desired)
                : (0, desired);
            var (x, width) = Axis(left, right, centerX, desired.Width);
            var (y, height) = Axis(top, bottom, centerY, desired.Height);
            var rect = new Rect(x, y, width, height);
            visiting.Remove(child);
            result[child] = rect;
            return rect;
        }
        foreach (var child in children) Place(child);
        return result;
    }
}
