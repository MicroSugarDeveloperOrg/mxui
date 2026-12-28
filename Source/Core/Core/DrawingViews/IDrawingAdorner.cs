namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingAdorner : IDrawingDecorator
{
    IDrawingElement? AdornedElement { get; set; }
}
public interface IDrawingAdornerLayer : IDrawingElement
{
    void Add(IDrawingAdorner adorner);
    bool Remove(IDrawingAdorner adorner);
    IReadOnlyList<IDrawingAdorner> GetAdorners(IDrawingElement element);
}
