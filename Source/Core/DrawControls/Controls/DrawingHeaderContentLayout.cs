using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls;
public enum HeaderContentLayoutPart { Header, Cover, Content, Footer, Decoration }
/// <summary>Optional vertical slot layout; supplied visuals control dimensions, padding and appearance.</summary>
public class DrawingHeaderContentLayout : DrawingPanel
{
    public static readonly BindableProperty<DrawingElement, HeaderContentLayoutPart> PartProperty = BindableProperty<DrawingElement, HeaderContentLayoutPart>.CreateAttached("HeaderContentPart", HeaderContentLayoutPart.Content, options: BindablePropertyOptions.AffectsParentMeasure);
    public static HeaderContentLayoutPart GetPart(DrawingElement element) => element.GetValue(PartProperty);
    public static void SetPart(DrawingElement element, HeaderContentLayoutPart value) => element.SetValue(PartProperty, value);
    private DrawingElement? Part(HeaderContentLayoutPart part) => Children.OfType<DrawingElement>().FirstOrDefault(child => child.IsVisible && !child.IsDisposed && GetPart(child) == part);
    protected override Size MeasureOverride(Size constraint)
    {
        double width = 0, height = 0;
        foreach (var part in new[] { HeaderContentLayoutPart.Header, HeaderContentLayoutPart.Cover, HeaderContentLayoutPart.Content, HeaderContentLayoutPart.Footer })
            if (Part(part) is { } child) { child.Measure(constraint.Width, double.PositiveInfinity); width = Math.Max(width, child.DesiredSize.Width); height += child.DesiredSize.Height; }
        foreach (var child in Children.OfType<DrawingElement>()) if (child.IsVisible && !child.IsDisposed && GetPart(child) == HeaderContentLayoutPart.Decoration) child.Measure(constraint.Width, constraint.Height);
        return new(Math.Min(constraint.Width, width), Math.Min(constraint.Height, height));
    }
    protected override void ArrangeOverride(Size size)
    {
        var header = Part(HeaderContentLayoutPart.Header); var cover = Part(HeaderContentLayoutPart.Cover); var body = Part(HeaderContentLayoutPart.Content); var footer = Part(HeaderContentLayoutPart.Footer);
        double y = 0;
        foreach (var child in new[] { header, cover }) if (child is not null) { child.Arrange(new Rect(0, y, size.Width, child.DesiredSize.Height)); y += child.DesiredSize.Height; }
        var bodyHeight = Math.Max(0, size.Height - y - (footer?.DesiredSize.Height ?? 0));
        body?.Arrange(new Rect(0, y, size.Width, bodyHeight)); y += bodyHeight;
        footer?.Arrange(new Rect(0, y, size.Width, footer.DesiredSize.Height));
        foreach (var child in Children.OfType<DrawingElement>()) if (GetPart(child) == HeaderContentLayoutPart.Decoration) child.Arrange(new Rect(size));
    }
}
