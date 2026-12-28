namespace MicroSugar.Mxui.DrawControls;

/// <summary>Scene is clipped to the drawing surface; Native uses the platform popup primitive.
/// Native does not promise desktop per-pixel alpha or a separate OS window on mobile/browser.</summary>
public enum DrawingPopupPresentationMode { Scene, Native }

/// <summary>Optional presentation choice, kept separate from third-party popup implementations.</summary>
public interface IDrawingPopupPresentationMode
{
    DrawingPopupPresentationMode PresentationMode { get; }
}
