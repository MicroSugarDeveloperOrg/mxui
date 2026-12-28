namespace MicroSugar.Mxui.Rendering;

/// <summary>A platform adapter. Events and methods run on its UI thread.
/// RequestFrame must schedule a future native paint/frame callback, never invoke Frame inline.
/// StateChanged must precede destruction of an available surface, so renderers can release resources.
/// Every geometry, visibility, availability or generation change raises StateChanged.</summary>
public interface IRenderSurfaceHost : IDisposable
{
    IRenderSurface Surface { get; }
    IPlatformView PlatformView { get; }
    bool IsVisible { get; }
    event EventHandler? StateChanged;
    event EventHandler? Frame;
    void SetFrame(Rect rect);
    void RequestFrame();
    void CancelFrame();
}
