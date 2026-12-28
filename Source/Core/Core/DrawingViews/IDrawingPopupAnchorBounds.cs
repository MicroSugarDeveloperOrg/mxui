namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional target-local rectangle placement. Top/bottom placement centers on
/// the rectangle. Null retains whole-target placement; an empty rectangle dismisses
/// the popup. Hosts query current geometry without retaining drawing resources.</summary>
public interface IDrawingPopupAnchorBounds
{
    Rect? PlacementAnchorBounds { get; }
}
