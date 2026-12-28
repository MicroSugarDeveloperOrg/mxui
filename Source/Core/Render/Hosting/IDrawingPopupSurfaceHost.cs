using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Rendering.Hosting;

/// <summary>Optional native-surface connection supplied by the mounting adapter, never a global cache.</summary>
public interface IDrawingPopupSurfaceSource
{
    void SetPopupSurfaceHost(IDrawingPopupSurfaceHost? host);
}

public interface IDrawingPopupSurfaceHost
{
    event EventHandler? GeometryChanged;
    IDrawingPopupSurface CreatePopup(IDrawingContent content, IDrawingPopupPresentation popup, Action closed);
}

/// <summary>Owns only the native presentation. Content remains borrowed and can be reopened.</summary>
public interface IDrawingPopupSurface : IDisposable
{
    void Present(Rect anchorBounds, Size size);
}

/// <summary>Optional platform support for constrained placement and native light-dismiss focus return.</summary>
public interface IDrawingNativePopupSurface : IDrawingPopupSurface
{
    /// <summary>True during the close callback when the platform has not handed focus to another view.</summary>
    bool RestoreFocusAfterDismissal { get; }
    /// <summary>Bounds and available region share the placement target's local coordinate space.</summary>
    void Present(Rect anchorBounds, Size size, Rect? region);
}

/// <summary>Available pane inherited from a parent native surface, in this surface's target coordinates.</summary>
public interface IDrawingNestedPopupSurface : IDrawingNativePopupSurface
{
    Rect? InheritedPlacementRegion { get; }
}
