namespace MicroSugar.Mxui;

/// <summary>Shared DIP geometry for native bridges with explicit coordinate placement.
/// Native implementations remain responsible for screen bounds and DPI conversion.</summary>
public static class PopupAnchorPlacement
{
    /// <summary>Fits an explicitly placed native popup to a work area in the same coordinate system.</summary>
    public static Rect Fit(Rect anchor,Rect popup,Rect area,PopupPlacement side,bool flip)
    {
        var x=popup.X; var y=popup.Y;
        if(flip)
        {
            if(side==PopupPlacement.Bottom && popup.Bottom>area.Bottom && anchor.Top-area.Top>area.Bottom-anchor.Bottom)
                y=anchor.Top-popup.Height-(popup.Top-anchor.Bottom);
            else if(side==PopupPlacement.Top && popup.Top<area.Top && area.Bottom-anchor.Bottom>anchor.Top-area.Top)
                y=anchor.Bottom+(anchor.Top-popup.Bottom);
            else if(side==PopupPlacement.Right && popup.Right>area.Right && anchor.Left-area.Left>area.Right-anchor.Right)
                x=anchor.Left-popup.Width-(popup.Left-anchor.Right);
            else if(side==PopupPlacement.Left && popup.Left<area.Left && area.Right-anchor.Right>anchor.Left-area.Left)
                x=anchor.Right+(anchor.Left-popup.Right);
        }
        return new Rect(Math.Max(area.Left,Math.Min(x,area.Right-popup.Width)),Math.Max(area.Top,Math.Min(y,area.Bottom-popup.Height)),popup.Width,popup.Height);
    }
    public static Point Place(Rect anchor, Size size, PopupPlacement placement, double x = 0, double y = 0)
    {
        var left = anchor.Left; var top = anchor.Bottom;
        switch (placement)
        {
            case PopupPlacement.Top: top = anchor.Top-size.Height; break;
            case PopupPlacement.Left: left = anchor.Left-size.Width; top = anchor.Top; break;
            case PopupPlacement.Right: left = anchor.Right; top = anchor.Top; break;
            case PopupPlacement.Relative: top = anchor.Top; break;
            case PopupPlacement.Center: left = anchor.Left+(anchor.Width-size.Width)/2; top = anchor.Top+(anchor.Height-size.Height)/2; break;
        }
        return new Point(left+x,top+y);
    }
}
