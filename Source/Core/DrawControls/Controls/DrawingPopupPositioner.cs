namespace MicroSugar.Mxui.DrawControls;

/// <summary>Point on the anchor rectangle a popup is positioned against (standard PopupAnchor).</summary>
public enum PopupAnchor { None, Top, Bottom, Left, Right, TopLeft, TopRight, BottomLeft, BottomRight }

/// <summary>Direction the popup extends from its anchor point (standard PopupGravity).</summary>
public enum PopupGravity { None, Top, Bottom, Left, Right, TopLeft, TopRight, BottomLeft, BottomRight }

/// <summary>How a popup that would leave the viewport is adjusted (standard PopupPositionerConstraintAdjustment).
/// Flip mirrors anchor and gravity on that axis, Slide moves the popup inside, Resize shrinks it to fit.</summary>
[Flags]
public enum PopupPositionerConstraintAdjustment
{
    None = 0, SlideX = 1, SlideY = 2, FlipX = 4, FlipY = 8, ResizeX = 16, ResizeY = 32,
    All = SlideX | SlideY | FlipX | FlipY | ResizeX | ResizeY
}

/// <summary>Placement inputs a <see cref="CustomPopupPlacementCallback"/> may change. AnchorRectangle is in the
/// placement target's coordinates; Offset is in logical pixels.</summary>
public sealed class CustomPopupPlacement(Size popupSize, IDrawingElement target)
{
    public Size PopupSize { get; } = popupSize;
    public IDrawingElement Target { get; } = target;
    public Rect AnchorRectangle { get; set; }
    public PopupAnchor Anchor { get; set; }
    public PopupGravity Gravity { get; set; }
    public PopupPositionerConstraintAdjustment ConstraintAdjustment { get; set; }
    public Point Offset { get; set; }
}

/// <summary>Adjusts a popup's anchor, gravity, constraints and offset just before it is positioned.</summary>
public delegate void CustomPopupPlacementCallback(CustomPopupPlacement parameters);

/// <summary>Anchor/gravity positioning with flip, slide and resize constraints, in viewport coordinates.</summary>
internal static class DrawingPopupPositioner
{
    internal static (PopupAnchor Anchor, PopupGravity Gravity) Defaults(PopupPlacement placement, PopupGravity gravity)
    {
        if (gravity != PopupGravity.None)
            return (placement switch
            {
                PopupPlacement.Top => PopupAnchor.Top, PopupPlacement.Bottom => PopupAnchor.Bottom,
                PopupPlacement.Left => PopupAnchor.Left, PopupPlacement.Right => PopupAnchor.Right,
                PopupPlacement.Relative => PopupAnchor.TopLeft, _ => PopupAnchor.None
            }, gravity);
        return placement switch
        {
            PopupPlacement.Top => (PopupAnchor.TopLeft, PopupGravity.TopRight),
            PopupPlacement.Left => (PopupAnchor.TopLeft, PopupGravity.BottomLeft),
            PopupPlacement.Right => (PopupAnchor.TopRight, PopupGravity.BottomRight),
            PopupPlacement.Relative => (PopupAnchor.TopLeft, PopupGravity.BottomRight),
            PopupPlacement.Center => (PopupAnchor.None, PopupGravity.None),
            _ => (PopupAnchor.BottomLeft, PopupGravity.BottomRight)
        };
    }

    internal static Rect Place(Rect anchorRect, Size viewport, Size size, PopupAnchor anchor, PopupGravity gravity,
        PopupPositionerConstraintAdjustment constraints, Point offset, bool rightToLeft)
    {
        if (rightToLeft) { anchor = (PopupAnchor)MirrorX((int)anchor); gravity = (PopupGravity)MirrorX((int)gravity); offset = new Point(-offset.X, offset.Y); }
        var rect = Position(anchorRect, size, anchor, gravity, offset);
        if ((constraints & PopupPositionerConstraintAdjustment.FlipX) != 0 && OverflowX(rect, viewport) > 0)
        {
            var flipped = Position(anchorRect, size, (PopupAnchor)MirrorX((int)anchor), (PopupGravity)MirrorX((int)gravity), new Point(-offset.X, offset.Y));
            if (OverflowX(flipped, viewport) < OverflowX(rect, viewport)) rect = flipped;
        }
        if ((constraints & PopupPositionerConstraintAdjustment.FlipY) != 0 && OverflowY(rect, viewport) > 0)
        {
            var mirrored = Position(anchorRect, size, (PopupAnchor)MirrorY((int)anchor), (PopupGravity)MirrorY((int)gravity), new Point(offset.X, -offset.Y));
            var flipped = new Rect(rect.X, mirrored.Y, rect.Width, rect.Height);
            if (OverflowY(flipped, viewport) < OverflowY(rect, viewport)) rect = flipped;
        }
        double x = rect.X, y = rect.Y, width = rect.Width, height = rect.Height;
        if ((constraints & PopupPositionerConstraintAdjustment.SlideX) != 0) x = Math.Max(0, Math.Min(x, viewport.Width - width));
        if ((constraints & PopupPositionerConstraintAdjustment.SlideY) != 0) y = Math.Max(0, Math.Min(y, viewport.Height - height));
        if ((constraints & PopupPositionerConstraintAdjustment.ResizeX) != 0) { var left = Math.Max(0, x); width = Math.Max(0, Math.Min(x + width, viewport.Width) - left); x = left; }
        if ((constraints & PopupPositionerConstraintAdjustment.ResizeY) != 0) { var top = Math.Max(0, y); height = Math.Max(0, Math.Min(y + height, viewport.Height) - top); y = top; }
        return new Rect(x, y, width, height);
    }

    private static Rect Position(Rect anchor, Size size, PopupAnchor edge, PopupGravity gravity, Point offset)
    {
        var px = edge is PopupAnchor.Left or PopupAnchor.TopLeft or PopupAnchor.BottomLeft ? anchor.Left :
            edge is PopupAnchor.Right or PopupAnchor.TopRight or PopupAnchor.BottomRight ? anchor.Right : anchor.X + anchor.Width / 2;
        var py = edge is PopupAnchor.Top or PopupAnchor.TopLeft or PopupAnchor.TopRight ? anchor.Top :
            edge is PopupAnchor.Bottom or PopupAnchor.BottomLeft or PopupAnchor.BottomRight ? anchor.Bottom : anchor.Y + anchor.Height / 2;
        var x = gravity is PopupGravity.Left or PopupGravity.TopLeft or PopupGravity.BottomLeft ? px - size.Width :
            gravity is PopupGravity.Right or PopupGravity.TopRight or PopupGravity.BottomRight ? px : px - size.Width / 2;
        var y = gravity is PopupGravity.Top or PopupGravity.TopLeft or PopupGravity.TopRight ? py - size.Height :
            gravity is PopupGravity.Bottom or PopupGravity.BottomLeft or PopupGravity.BottomRight ? py : py - size.Height / 2;
        return new Rect(x + offset.X, y + offset.Y, size.Width, size.Height);
    }

    private static double OverflowX(Rect r, Size v) => Math.Max(0, -r.X) + Math.Max(0, r.Right - v.Width);
    private static double OverflowY(Rect r, Size v) => Math.Max(0, -r.Y) + Math.Max(0, r.Bottom - v.Height);

    // Anchor and gravity share member order: None, Top, Bottom, Left, Right, TopLeft, TopRight, BottomLeft, BottomRight.
    private static int MirrorX(int v) => v switch { 3 => 4, 4 => 3, 5 => 6, 6 => 5, 7 => 8, 8 => 7, _ => v };
    private static int MirrorY(int v) => v switch { 1 => 2, 2 => 1, 5 => 7, 7 => 5, 6 => 8, 8 => 6, _ => v };
}
