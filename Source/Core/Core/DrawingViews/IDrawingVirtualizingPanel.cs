namespace MicroSugar.Mxui.DrawControls;

/// <summary>Geometry policy for a vertical items viewport. Implementations must be deterministic for
/// a snapshot, return finite content-space rectangles and a contiguous bounded realization range.
/// Do not generate, dispose, reorder or reparent containers. The owning control measures/arranges them.</summary>
public interface IDrawingVirtualizingPanel : IDrawingContainer
{
    event EventHandler? LayoutChanged;
    double GetTotalExtent(DrawingItemsLayoutContext context);
    DrawingItemRange GetRealizationRange(DrawingItemsLayoutContext context);
    Rect GetItemBounds(DrawingItemsLayoutContext context, int index);
}
