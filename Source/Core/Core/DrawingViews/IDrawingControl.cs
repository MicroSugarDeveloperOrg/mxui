namespace MicroSugar.Mxui.DrawControls;

/// <summary>A styleable self-drawn control. Native IView implementations never inherit this interface.</summary>
public interface IDrawingControl : IDrawingElement, IStyleable
{
    bool IsEnabled { get; set; }
}
