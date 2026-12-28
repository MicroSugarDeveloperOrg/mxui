using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional committed pointer-presence query, independent of scrollbar appearance or content types.</summary>
public interface IDrawingPointerPresence
{
    bool IsMouseOver(IDrawingElement element);
}

/// <summary>Optional popup ownership. Presentation may use the scene or an attached platform surface;
/// content and dismissal policy belong to the popup.</summary>
public interface IDrawingPopupHost : IDrawingRoot
{
    void MountPopup(IDrawingPopupPresentation popup);
    void UnmountPopup(IDrawingPopupPresentation popup);
}

/// <summary>Optional scene policy check before a platform-owned editor handles a press.
/// Coordinates are root-local. Returns true when popup policy consumes the native event;
/// does not dispatch drawing pointer handlers, change editor selection or acquire capture.</summary>
public interface IDrawingNativePointerPreview
{
    bool PreviewNativePointerPressed(PointerEventArgs args);
}

/// <summary>Static popup placement and input policy; no control-type inspection is required by a host.</summary>
public interface IDrawingPopupPresentation : IDrawingPopup
{
    Point? PlacementAnchor { get; }
    Size MeasureForPlacement(double width, double height);
    void ValidatePlacement();
    bool ContainsInputTarget(IDrawingElement? hit);
    void DismissFromPointer();
    bool DismissFromKey(KeyEventArgs args);
}

/// <summary>Optional post-layout/presentation refresh. The owner holds and disposes the registration.</summary>
public interface IDrawingPostLayoutHost
{
    IDisposable RegisterPostLayout(IDrawingElement owner, Action refresh);
}

/// <summary>Additional data-template scopes exposed by a root, in lookup order.</summary>
public interface IDrawingDataTemplateFallbackHost
{
    IReadOnlyList<IDrawingDataTemplateHost> DataTemplateFallbackHosts { get; }
}

/// <summary>Optional root-local committed mouse position for interaction regions spanning sibling visuals.</summary>
public interface IDrawingPointerPosition
{
    Point? MousePosition { get; }
}
