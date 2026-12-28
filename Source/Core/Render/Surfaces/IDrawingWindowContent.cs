using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional native surface geometry in window content coordinates.</summary>
public interface IDrawingWindowGeometryContent
{
    /// <summary>Surface origin in the window's logical content coordinates; null when unavailable.</summary>
    Point? NativeContentOrigin { get; set; }
    event EventHandler? NativeContentOriginChanged;
}

/// <summary>Optional host connection for chrome input and retained input geometry; no native resources or GPU readback.</summary>
public interface IDrawingWindowContent
{
    IWindow? Window { get; set; }
    /// <summary>The native view hosting this content; routed commands the drawing tree leaves unhandled continue there.</summary>
    Input.ICommandTarget? CommandHost { get; set; }
    bool HitTestWindowMaximize(Point point);
    void OnWindowCaptionPointer(PointerPhase phase, Point point);
    Action? ValidateWindowPresentation { get; set; }
    Func<WindowChromeRole, PointerEventArgs, bool>? WindowChromeHandler { get; set; }
    Func<bool>? NeedsWindowInputRegion { get; set; }
    event EventHandler? WindowInputRegionChanged;
    WindowInputRegion? WindowInputRegion { get; }
}
