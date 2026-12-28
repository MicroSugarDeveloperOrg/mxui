namespace MicroSugar.Mxui.DrawControls;

public enum MessageKind { Information, Success, Warning, Error, Loading }

/// <summary>Lookless, non-modal feedback inside a drawing surface.</summary>
public interface IDrawingMessage : IDrawingPopup
{
    MessageKind Kind { get; set; }
    TimeSpan Duration { get; set; }
    bool PauseOnHover { get; set; }
    double Top { get; set; }
    Task Completion { get; }
    bool Show(IDrawingElement target);
}
