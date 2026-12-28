namespace MicroSugar.Mxui.DrawControls;

/// <summary>Handler-free overlay inside the placement target's mounted drawing scene.</summary>
public interface IDrawingPopup : IDrawingContentControl
{
    bool IsOpen { get; set; }
    IDrawingElement? PlacementTarget { get; set; }
    double MaxPopupHeight { get; set; }
    bool IsLightDismissEnabled { get; set; }
    PopupPlacement Placement { get; set; }
    double HorizontalOffset { get; set; }
    double VerticalOffset { get; set; }
    bool MatchTargetWidth { get; set; }
    event EventHandler? Opened;
    event EventHandler? Closed;
    void Close(bool restoreFocus = true);
}
