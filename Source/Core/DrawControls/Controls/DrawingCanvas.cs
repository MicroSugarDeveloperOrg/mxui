using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Physical absolute coordinates. Children measure unbounded; positioned
/// contents never enlarge the Canvas desired size. Set an explicit extent for scrolling.</summary>
public class DrawingCanvas : DrawingPanel
{
    public override Type? ChildClipStateOwner => typeof(DrawingCanvas);
    private static BindableProperty<DrawingElement, double> Position(string name) => BindableProperty<DrawingElement, double>.CreateAttached(name, double.NaN,
        validateValue: static (_, value) => !double.IsInfinity(value), propertyChanged: static (child, _, _) => child.VisualParent?.InvalidateArrange());
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.NaN)]
    public static readonly BindableProperty<DrawingElement, double> LeftProperty = Position("Left");
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.NaN)]
    public static readonly BindableProperty<DrawingElement, double> TopProperty = Position("Top");
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.NaN)]
    public static readonly BindableProperty<DrawingElement, double> RightProperty = Position("Right");
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.NaN)]
    public static readonly BindableProperty<DrawingElement, double> BottomProperty = Position("Bottom");
    public static double GetLeft(DrawingElement child) => child.GetValue(LeftProperty);
    public static void SetLeft(DrawingElement child, double value) => SetPosition(child, LeftProperty, value);
    public static double GetTop(DrawingElement child) => child.GetValue(TopProperty);
    public static void SetTop(DrawingElement child, double value) => SetPosition(child, TopProperty, value);
    public static double GetRight(DrawingElement child) => child.GetValue(RightProperty);
    public static void SetRight(DrawingElement child, double value) => SetPosition(child, RightProperty, value);
    public static double GetBottom(DrawingElement child) => child.GetValue(BottomProperty);
    public static void SetBottom(DrawingElement child, double value) => SetPosition(child, BottomProperty, value);
    private static void SetPosition(DrawingElement child, BindableProperty<DrawingElement, double> property, double value)
    { if(child is null)throw new ArgumentNullException(nameof(child));if(double.IsInfinity(value))throw new ArgumentOutOfRangeException(nameof(value));child.SetValue(property,value); }
    protected override Size MeasureOverride(Size constraint)
    {
        foreach (var child in Children.ToArray())
            if (!IsDisposed && !child.IsDisposed && child.IsVisible && ReferenceEquals(child.VisualParent, this)) child.Measure(double.PositiveInfinity, double.PositiveInfinity);
        return Size.Zero;
    }
    protected override void ArrangeOverride(Size size)
    {
        foreach (var child in Children.ToArray())
        {
            if (IsDisposed) break;
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, this)) continue;
            var width = child.DesiredSize.Width; var height = child.DesiredSize.Height;
            var element = child as DrawingElement;
            var left = element is null ? double.NaN : GetLeft(element); var right = element is null ? double.NaN : GetRight(element);
            var top = element is null ? double.NaN : GetTop(element); var bottom = element is null ? double.NaN : GetBottom(element);
            var x = !double.IsNaN(left) ? left : !double.IsNaN(right) ? size.Width - right - width : 0;
            var y = !double.IsNaN(top) ? top : !double.IsNaN(bottom) ? size.Height - bottom - height : 0;
            DrawingFlowLayout.ArrangePhysical(child, new Rect(x, y, width, height));
        }
    }
}
