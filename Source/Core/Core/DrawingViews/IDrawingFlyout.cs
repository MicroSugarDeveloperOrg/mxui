namespace MicroSugar.Mxui.DrawControls;

/// <summary>Content popup with a checked show/hide entry point. It is not a native popup window.</summary>
public interface IDrawingFlyout : IDrawingPopup
{
    bool ShowAt(IDrawingElement target);
    void Hide();
}
