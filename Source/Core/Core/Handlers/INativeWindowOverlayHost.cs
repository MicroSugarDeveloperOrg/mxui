namespace MicroSugar.Mxui;

/// <summary>Optional desktop bridge capability for a nonactivating, input-transparent overlay.
/// Bounds are owner-client DIP. The returned lease owns the native window, not the supplied content.
/// Dispose detaches content and closes the overlay. No surface capture or GPU readback is involved.</summary>
public interface INativeWindowOverlayHost
{
    IDisposable ShowOverlay(IView content, Rect clientBounds);
}
