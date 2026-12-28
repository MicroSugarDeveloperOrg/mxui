namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingMenuItem
{
    private IDisposable? _hoverClose;
    private void CancelHoverClose() { var close = _hoverClose; _hoverClose = null; close?.Dispose(); }
    internal void CancelHoverCloseChain()
    { CancelHoverClose(); for (var parent = LogicalParent; parent is DrawingMenuItem item; parent = parent.LogicalParent) item.CancelHoverClose(); }
    internal bool ContainsMouse(IDrawingPointerPresence mouse)
    { if (mouse.IsMouseOver(this) || _popup is not null && mouse.IsMouseOver(_popup)) return true; return Items.OfType<DrawingMenuItem>().Any(item => item.IsSubMenuOpen && item.ContainsMouse(mouse)); }
    private void ScheduleHoverClose()
    {
        CancelHoverClose();
        if (UsesInlineChildren || !IsSubMenuOpen || VisualRoot is not IDrawingFrameClock clock || NavigationMenu?.SubMenuTrigger == DrawingMenuOpenTrigger.Click) return;
        double elapsed = 0;
        _hoverClose = clock.SubscribeFrames(this, delta =>
        {
            elapsed += Math.Max(0, delta.TotalSeconds); if (elapsed < .1) return true;
            _hoverClose = null;
            if (!OwnsMenuFocus && VisualRoot is IDrawingPointerPresence mouse && !ContainsMouse(mouse)) { CloseSubMenu(); SetSelected(false); }
            return false;
        });
    }
}
