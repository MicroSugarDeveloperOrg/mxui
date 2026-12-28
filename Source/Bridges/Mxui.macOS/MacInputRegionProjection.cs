namespace MicroSugar.Mxui.macOS;

/// <summary>AppKit screen/client coordinates are points, not backing pixels.
/// AppKit performs screen-to-view conversion; this policy normalizes its result.</summary>
internal static class MacInputRegionProjection
{
    internal static bool Contains(WindowInputRegion region, Point screen, Rect frame,
        Point local, Rect bounds, bool flipped)
    {
        if (!Finite(screen) || !Valid(frame) || !Finite(local) || !Valid(bounds) ||
            screen.X < frame.X || screen.Y < frame.Y || screen.X >= frame.Right || screen.Y >= frame.Bottom) return false;
        var x = (local.X - bounds.X) / bounds.Width;
        var y = (local.Y - bounds.Y) / bounds.Height;
        if (!flipped) y = 1 - y;
        // Only actual chrome inside the window frame bypasses client geometry.
        return x < 0 || x >= 1 || y < 0 || y >= 1 || region.Contains(new Point(x, y));
    }
    private static bool Finite(Point point) => double.IsFinite(point.X) && double.IsFinite(point.Y);
    private static bool Valid(Rect rect) => double.IsFinite(rect.X) && double.IsFinite(rect.Y) &&
        double.IsFinite(rect.Width) && double.IsFinite(rect.Height) && rect.Width > 0 && rect.Height > 0 &&
        double.IsFinite(rect.Right) && double.IsFinite(rect.Bottom);
}
