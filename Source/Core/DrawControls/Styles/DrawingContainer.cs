using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Standard container queries: an element with a Sizing other than Normal is a query container whose arranged
/// width/height (ContainerWidth / ContainerHeight) style queries compare against; Name lets a query pick a container.
/// Queries are selectors (<see cref="DrawingStyleSelector.ContainerQuery"/>), re-evaluated when the container resizes.</summary>
public static class DrawingContainer
{
    public static readonly BindableProperty<DrawingElement, string?> NameProperty =
        BindableProperty<DrawingElement, string?>.CreateAttached(typeof(DrawingContainer), "ContainerName", null);
    public static string? GetName(DrawingElement element) => element.GetValue(NameProperty);
    public static void SetName(DrawingElement element, string? value) => element.SetValue(NameProperty, value);

    public static readonly BindableProperty<DrawingElement, ContainerSizing> SizingProperty =
        BindableProperty<DrawingElement, ContainerSizing>.CreateAttached(typeof(DrawingContainer), "ContainerSizing", ContainerSizing.Normal,
            validateValue: static (_, value) => value is >= ContainerSizing.Normal and <= ContainerSizing.WidthAndHeight,
            propertyChanged: static (element, old, value) =>
            {
                if (old == ContainerSizing.Normal) element.SizeChanged += ContainerResized;
                if (value == ContainerSizing.Normal) element.SizeChanged -= ContainerResized;
                Publish(element);
            });
    public static ContainerSizing GetSizing(DrawingElement element) => element.GetValue(SizingProperty);
    public static void SetSizing(DrawingElement element, ContainerSizing value) => element.SetValue(SizingProperty, value);

    /// <summary>The container's arranged width while its Sizing reads width (NaN otherwise). Set by layout.</summary>
    public static readonly BindableProperty<DrawingElement, double> WidthProperty =
        BindableProperty<DrawingElement, double>.CreateAttached(typeof(DrawingContainer), "ContainerWidth", double.NaN);
    /// <summary>The container's arranged height while its Sizing reads height (NaN otherwise). Set by layout.</summary>
    public static readonly BindableProperty<DrawingElement, double> HeightProperty =
        BindableProperty<DrawingElement, double>.CreateAttached(typeof(DrawingContainer), "ContainerHeight", double.NaN);
    public static double GetWidth(DrawingElement element) => element.GetValue(WidthProperty);
    public static double GetHeight(DrawingElement element) => element.GetValue(HeightProperty);

    private static void ContainerResized(object? sender, EventArgs e) { if (sender is DrawingElement element) Publish(element); }
    private static void Publish(DrawingElement element)
    {
        var sizing = element.GetValue(SizingProperty);
        element.SetValue(WidthProperty, sizing is ContainerSizing.Width or ContainerSizing.WidthAndHeight ? element.LayoutRect.Width : double.NaN);
        element.SetValue(HeightProperty, sizing is ContainerSizing.Height or ContainerSizing.WidthAndHeight ? element.LayoutRect.Height : double.NaN);
    }
}

/// <summary>A numeric style-query condition (standard StyleQueryComparisonOperator) carried by a property selector.</summary>
internal sealed record DrawingStyleQueryComparison(StyleQueryComparisonOperator Operator, double Operand)
{
    internal bool Matches(object? value)
    {
        if (value is not double actual || double.IsNaN(actual)) return false;
        return Operator switch
        {
            StyleQueryComparisonOperator.Equals => actual == Operand,
            StyleQueryComparisonOperator.LessThan => actual < Operand,
            StyleQueryComparisonOperator.GreaterThan => actual > Operand,
            StyleQueryComparisonOperator.LessThanOrEquals => actual <= Operand,
            StyleQueryComparisonOperator.GreaterThanOrEquals => actual >= Operand,
            _ => false
        };
    }
}
