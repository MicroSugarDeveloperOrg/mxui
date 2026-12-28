namespace MicroSugar.Mxui.DrawControls;

// Horizontal virtualization (VirtualizingStackPanel.Orientation = Horizontal). The realization pipeline keeps working
// in main-axis terms: offsets, extents and the measured/sparse index run along the scroll direction, and "width" means
// across it. Only the physical edges transpose: child measure/arrange and the bounds this control reports. The scroll
// viewer drives a horizontal list through the two-dimensional viewport path (HorizontalViewport) instead of the
// vertical item path, so vertical lists keep their exact behavior.
public partial class DrawingVirtualizingItemsControl
{
    /// <summary>Initial main-axis extent of a not yet measured horizontal item, when no row estimate is configured.</summary>
    private const double DefaultHorizontalItemExtent = 64;
    private bool _horizontalLayout;
    private HorizontalViewportAdapter? _horizontalViewport;

    /// <summary>Whether the items panel stacks horizontally, so this list scrolls horizontally.</summary>
    internal bool IsHorizontal => ItemsPanelRoot is DrawingVirtualizingStackPanel { IsHorizontalStack: true };
    /// <summary>The two-dimensional viewport a scroll viewer uses for a horizontal list; null for a vertical one.</summary>
    internal IDrawingSpatialViewport? HorizontalViewport => IsHorizontal ? _horizontalViewport ??= new(this) : null;

    private Rect ToPhysical(Rect logical) => _horizontalLayout ? new Rect(logical.Y, logical.X, logical.Height, logical.Width) : logical;

    /// <summary>Measured extents are lengths along the scroll direction, so a direction change discards them.</summary>
    private void SyncOrientation()
    {
        var horizontal = IsHorizontal;
        if (horizontal == _horizontalLayout) return;
        _horizontalLayout = horizontal;
        ClearAutomaticMeasurements();
        if (_sparseOverrides is not null && ReferenceEquals(_sparseOverrides, _measuredExtents)) _sparseIndex = null;
    }

    private void SetHorizontalViewport(Rect viewport)
    {
        if (IsDisposed || !IsHorizontal) return;
        SyncOrientation();
        UpdateViewportWidth(viewport.Height);
        SetSparseViewport(viewport.X, viewport.Width, _itemExtent > 0 ? _itemExtent : DefaultHorizontalItemExtent, _measuredExtents, _overscan);
    }

    private sealed class HorizontalViewportAdapter(DrawingVirtualizingItemsControl owner) : IDrawingSpatialViewport
    {
        public Size Extent => new(owner.TotalExtent, owner._viewportWidth);
        public Rect Viewport => new(owner._verticalOffset, 0, owner._viewportHeight, owner._viewportWidth);
        public void SetViewport(Rect viewport) => owner.SetHorizontalViewport(viewport);
    }
}
