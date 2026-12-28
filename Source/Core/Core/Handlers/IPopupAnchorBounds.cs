namespace MicroSugar.Mxui;

/// <summary>Optional sub-view anchor, in PlacementTarget-local DIP, top-left origin.
/// Native bridges convert units/axes. Null retains the entire native target.</summary>
public interface IPopupAnchorBounds
{
    Rect? AnchorBounds { get; }
}

/// <summary>Optional placement area in PlacementTarget-local DIP. Null allows the normal platform work area.</summary>
public interface IPopupPlacementRegion
{
    Rect? PlacementRegion { get; }
}
