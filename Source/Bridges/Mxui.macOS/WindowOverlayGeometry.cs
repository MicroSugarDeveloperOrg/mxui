namespace MicroSugar.Mxui.macOS;

// AppKit points already are DIP. Retina backing pixels must not enter window placement.
internal static class WindowOverlayGeometry
{
    internal static Rect ContentRect(Rect bounds, double height, bool flipped) =>
        new(bounds.X, flipped ? bounds.Y : height - bounds.Y - bounds.Height, bounds.Width, bounds.Height);
}
