namespace MicroSugar.Mxui.DrawControls;

// Standard XAML ScrollViewer size-style members as views over Mxui's per-axis offsets and extents (Avalonia Vector is
// Mxui Point). The standard Size-valued Viewport is ViewportWidth / ViewportHeight here (Viewport is the viewport element part). AllowAutoHide / IsScrollInertiaEnabled are AutoHideScrollBars / IsInertiaEnabled (seed renames).
public partial class DrawingScrollViewer
{
    /// <summary>The scroll position (X horizontal, Y vertical); setting it scrolls.</summary>
    public Point Offset
    {
        get => new(HorizontalOffset, VerticalOffset);
        set => ScrollTo(value.X, value.Y);
    }
    /// <summary>The content size.</summary>
    public Size Extent => new(ExtentWidth, ExtentHeight);
    /// <summary>The largest Offset on each axis.</summary>
    public Point ScrollBarMaximum => new(ScrollableWidth, ScrollableExtent);
    /// <summary>One line step (arrow keys and scroll bar arrows).</summary>
    public Size SmallChange => new(16, 16);
    /// <summary>One page step (the viewport).</summary>
    public Size LargeChange => new(ViewportWidth, ViewportHeight);
}
