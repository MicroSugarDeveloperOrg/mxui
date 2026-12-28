using CoreGraphics;

namespace MicroSugar.Mxui.macOS;

internal static class MacResizeCursors
{
    private static readonly Lazy<NSCursor> NorthWestSouthEast = new(() => Create(true));
    private static readonly Lazy<NSCursor> NorthEastSouthWest = new(() => Create(false));
    internal static NSCursor Diagonal(bool northWestSouthEast) => northWestSouthEast ? NorthWestSouthEast.Value : NorthEastSouthWest.Value;
    private static NSCursor Create(bool descending)
    {
        if (OperatingSystem.IsMacOSVersionAtLeast(15))
            return NSCursor.GetFrameResizeCursor(descending ? NSCursorFrameResizePosition.TopLeft : NSCursorFrameResizePosition.TopRight,
                NSCursorFrameResizeDirections.All);
        // Older AppKit has no diagonal standard cursor. Keep one vector-backed cursor per direction.
        var image = NSImage.ImageWithSize(new CGSize(24, 24), false, _ =>
        {
            using var path = new NSBezierPath();
            CGPoint P(double x, double y) => new(12 + x, 12 + (descending ? -y : y));
            void Line(double ax, double ay, double bx, double by) { path.MoveTo(P(ax, ay)); path.LineTo(P(bx, by)); }
            Line(-6, -6, 6, 6); Line(-6, -6, -6, -1); Line(-6, -6, -1, -6);
            Line(6, 6, 6, 1); Line(6, 6, 1, 6);
            path.LineCapStyle = NSLineCapStyle.Round; path.LineJoinStyle = NSLineJoinStyle.Round;
            NSColor.White.SetStroke(); path.LineWidth = 4; path.Stroke();
            NSColor.Black.SetStroke(); path.LineWidth = 2; path.Stroke();
            return true;
        });
        return new NSCursor(image, new CGPoint(12, 12));
    }
}
