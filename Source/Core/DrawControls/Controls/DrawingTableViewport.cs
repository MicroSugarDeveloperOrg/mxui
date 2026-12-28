namespace MicroSugar.Mxui.DrawControls;

internal static class DrawingTableViewport
{
    internal static bool NeedsScrollingFallback(double viewport, double frozenWidth, double extent)
    {
        const double minimumScrollableWidth = 48;
        // A partially frozen table must leave room to reach its scrolling columns.
        // Move the entire prefix together so a merged cell cannot straddle two panes.
        return viewport > 0 && extent > viewport && frozenWidth > 0 && frozenWidth < extent &&
            viewport - frozenWidth < Math.Min(minimumScrollableWidth, viewport / 2);
    }
}
