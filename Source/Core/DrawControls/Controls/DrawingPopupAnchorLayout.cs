namespace MicroSugar.Mxui.DrawControls;
// Shared anchor geometry; input, content and arrow rendering remain with their own controls.
internal static class DrawingPopupAnchorLayout
{
    internal static Rect Place(Rect a, Size viewport, Size desired, bool rtl, ToolTipPlacement p, double placementGap, bool pointAtCenter, double horizontalOffset, double verticalOffset, out ToolTipPlacement actualPlacement, out Point anchorPoint, bool constrainToViewport = true)
    {
        if (rtl) p = p switch { ToolTipPlacement.TopLeft => ToolTipPlacement.TopRight, ToolTipPlacement.TopRight => ToolTipPlacement.TopLeft, ToolTipPlacement.BottomLeft => ToolTipPlacement.BottomRight, ToolTipPlacement.BottomRight => ToolTipPlacement.BottomLeft,
            ToolTipPlacement.Left => ToolTipPlacement.Right, ToolTipPlacement.Right => ToolTipPlacement.Left, ToolTipPlacement.LeftTop => ToolTipPlacement.RightTop, ToolTipPlacement.RightTop => ToolTipPlacement.LeftTop, ToolTipPlacement.LeftBottom => ToolTipPlacement.RightBottom, ToolTipPlacement.RightBottom => ToolTipPlacement.LeftBottom, _ => p };
        var side = (int)p / 3; var alignment = (int)p % 3;
        var w = desired.Width; var h = desired.Height; var gap = placementGap;
        var available = side switch { 0 => a.Top, 1 => viewport.Height - a.Bottom, 2 => a.Left, _ => viewport.Width - a.Right };
        var opposite = side switch { 0 => viewport.Height - a.Bottom, 1 => a.Top, 2 => viewport.Width - a.Right, _ => a.Left };
        if (constrainToViewport && available < (side < 2 ? h : w) + gap && opposite > available) side ^= 1;
        actualPlacement = (ToolTipPlacement)(side * 3 + alignment);
        double x, y;
        if (side < 2)
        {
            x = alignment switch { 1 => a.Left, 2 => a.Right - w, _ => a.Left + (a.Width - w) / 2 };
            if (pointAtCenter && alignment != 0) x = a.Left + a.Width / 2 - (alignment == 1 ? Math.Min(20, w / 2) : w - Math.Min(20, w / 2));
            y = side == 0 ? a.Top - h - gap : a.Bottom + gap;
        }
        else
        {
            x = side == 2 ? a.Left - w - gap : a.Right + gap;
            y = alignment switch { 1 => a.Top, 2 => a.Bottom - h, _ => a.Top + (a.Height - h) / 2 };
            if (pointAtCenter && alignment != 0) y = a.Top + a.Height / 2 - (alignment == 1 ? Math.Min(20, h / 2) : h - Math.Min(20, h / 2));
        }
        x += rtl ? -horizontalOffset : horizontalOffset; y += verticalOffset;
        if (constrainToViewport) { x = Clamp(x,0,viewport.Width-w); y = Clamp(y,0,viewport.Height-h); }
        var ax = alignment == 1 && !pointAtCenter ? a.Left + Math.Min(20, a.Width / 2) : alignment == 2 && !pointAtCenter ? a.Right - Math.Min(20, a.Width / 2) : a.Left + a.Width / 2;
        var ay = alignment == 1 && !pointAtCenter ? a.Top + Math.Min(20, a.Height / 2) : alignment == 2 && !pointAtCenter ? a.Bottom - Math.Min(20, a.Height / 2) : a.Top + a.Height / 2;
        anchorPoint = side < 2 ? new Point(Clamp(ax - x, Math.Min(14, w / 2), w - Math.Min(14, w / 2)), side == 0 ? h : 0)
            : new Point(side == 2 ? w : 0, Clamp(ay - y, Math.Min(14, h / 2), h - Math.Min(14, h / 2)));
        return new Rect(x, y, w, h);
    }
    private static double Clamp(double v, double min, double max) => Math.Max(min, Math.Min(v, Math.Max(min, max)));
}
