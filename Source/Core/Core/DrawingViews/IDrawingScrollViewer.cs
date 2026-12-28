namespace MicroSugar.Mxui.DrawControls;

/// <summary>Scrolling state within the drawing tree; native controls use IScrollViewer and ViewHandler.</summary>
public interface IDrawingScrollViewer : IDrawingContainer
{
    double VerticalOffset { get; }
    double ExtentHeight { get; }
    double ViewportHeight { get; }
    double ScrollableExtent { get; }
    event EventHandler? ScrollChanged;
    void ScrollTo(double verticalOffset);
}
