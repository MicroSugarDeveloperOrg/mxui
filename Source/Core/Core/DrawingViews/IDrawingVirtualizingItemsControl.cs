namespace MicroSugar.Mxui.DrawControls;

/// <summary>Vertical item viewport; the scroll host owns scrolling input and presentation.</summary>
public interface IDrawingVirtualizingItemsControl : IDrawingItemsControl
{
    double VerticalOffset { get; }
    double ViewportHeight { get; }
    double ItemExtent { get; }
    double TotalExtent { get; }
    /// <summary>False for an ordinary ItemsPanel, which measures and realizes the full source.</summary>
    bool IsVirtualizing { get; }
    event EventHandler? ViewportChanged;
    void SetViewport(double verticalOffset, double viewportHeight, double itemExtent, int overscan = 1);
    void SetVariableViewport(double verticalOffset, double viewportHeight, Func<int, double> itemExtent, int overscan = 1);
    void SetSparseViewport(double verticalOffset, double viewportHeight, double estimatedItemExtent,
        IReadOnlyDictionary<int, double> itemExtentOverrides, int overscan = 1);
    void RefreshViewport();
    double GetItemOffset(int index);
    /// <summary>Content-space bounds used by scrolling, including panel geometry and spacing.</summary>
    Rect GetItemBounds(int index);
}
