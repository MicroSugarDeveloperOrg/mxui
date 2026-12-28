namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional precise descendant-region reveal.</summary>
public interface IDrawingContentRegionScrollViewer : IDrawingContentScrollViewer
{
    /// <summary>Reveals a rectangle in the descendant element's local coordinates, such as its caret.</summary>
    void BringIntoView(IDrawingElement element, Rect localBounds);
}

/// <summary>Optional two-dimensional viewport for borrowed ordinary drawing content.</summary>
/// <remarks>The existing item-scrolling interface remains source-compatible.</remarks>
public interface IDrawingContentScrollViewer : IDrawingScrollViewer
{
    IDrawingElement? Content { get; set; }
    double HorizontalOffset { get; }
    double ExtentWidth { get; }
    double ViewportWidth { get; }
    double ScrollableWidth { get; }
    void ScrollTo(double horizontalOffset, double verticalOffset);
    /// <summary>Reveal content-coordinate bounds with minimum movement; visible targets stay put.</summary>
    void BringIntoView(Rect contentBounds);
    /// <summary>Reveal a visual descendant, accounting for scrolling and presentation transforms.</summary>
    void BringIntoView(IDrawingElement element);
}
