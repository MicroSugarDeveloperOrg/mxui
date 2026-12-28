namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional placement policy for anchored popups, independent of their visual template.</summary>
public interface IDrawingAnchoredPopupPlacement
{
    Rect PlaceAtAnchor(Rect anchor, Size viewport, Size desired, bool rightToLeft);
}
