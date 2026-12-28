namespace MicroSugar.Mxui.DrawControls;

/// <summary>Input policy independent of popup chrome and rendering backend.</summary>
public interface IDrawingPopupInputPolicy
{
    bool TakesFocusOnOpen { get; }
    bool DismissOnTab { get; }
}

/// <summary>How a flyout is shown (standard FlyoutShowMode): Standard takes focus; Transient leaves focus where it is;
/// TransientWithDismissOnPointerMoveAway also closes when the pointer moves well away from the flyout and its target.</summary>
public enum FlyoutShowMode { Standard, Transient, TransientWithDismissOnPointerMoveAway }

/// <summary>Optional: a popup shown as a flyout with a <see cref="FlyoutShowMode"/>.</summary>
public interface IDrawingFlyoutShowMode
{
    FlyoutShowMode ShowMode { get; }
}

/// <summary>Unclipped native placement intent. Screen overflow remains the platform's responsibility.</summary>
public interface IDrawingNativePopupPlacement
{
    DrawingNativePopupPlacement GetNativePlacement(Size targetSize, Size popupSize, bool rightToLeft);
}

public readonly record struct DrawingNativePopupPlacement(PopupPlacement Placement, double HorizontalOffset, double VerticalOffset);
