namespace MicroSugar.Mxui.DrawControls;

/// <summary>Actual native content geometry in the source scene's DIP coordinates.</summary>
public interface IDrawingNativePopupPlacementObserver
{
    void OnNativePopupPlaced(PopupPlacementResult result);
}

/// <summary>Theme-owned extra native surface space for out-of-bounds ink, such as arrows.</summary>
public interface IDrawingNativePopupPadding
{
    Thickness NativeSurfacePadding { get; }
}

/// <summary>Requests a per-pixel native popup presenter. Scene-local drawing is unaffected.</summary>
public interface IDrawingNativePopupTransparency
{
    bool IsEnableTransparent { get; }
}
