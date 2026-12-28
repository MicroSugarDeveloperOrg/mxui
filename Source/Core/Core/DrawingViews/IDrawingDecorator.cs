namespace MicroSugar.Mxui.DrawControls;

/// <summary>A structural, borrowed single child; no template or native handler is required.</summary>
public interface IDrawingDecorator : IDrawingContainer
{
    IDrawingElement? Child { get; set; }
}
