namespace MicroSugar.Mxui.DrawControls;

/// <summary>Styleable drawing-only linear container. Invisible children occupy no space.</summary>
public interface IDrawingStack : IDrawingControl, IDrawingContainer
{
    Orientation Orientation { get; set; }
    double Spacing { get; set; }
}
