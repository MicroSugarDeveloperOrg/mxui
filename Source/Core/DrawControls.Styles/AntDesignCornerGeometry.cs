namespace MicroSugar.Mxui.DrawControls.Styles;

internal static class AntDesignCornerGeometry
{
    internal static CornerRadius Keep(CornerRadius r, bool tl, bool tr, bool br, bool bl) => new(
        tl ? r.TopLeft : 0, tr ? r.TopRight : 0, br ? r.BottomRight : 0, bl ? r.BottomLeft : 0,
        tl ? r.TopLeftY : 0, tr ? r.TopRightY : 0, br ? r.BottomRightY : 0, bl ? r.BottomLeftY : 0);
}
