using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Vertical indexed stack geometry. Spacing participates in extent, visibility and scrolling.
/// Fixed, variable and sparse item extent indexes are supplied by the owning items control.</summary>
public partial class DrawingVirtualizingStackPanel : DrawingPanel, IDrawingVirtualizingPanel
{
    public static readonly BindableProperty<DrawingVirtualizingStackPanel, double> SpacingProperty =
        BindableProperty<DrawingVirtualizingStackPanel, double>.Create(nameof(Spacing), 0d,
            validateValue: static (_, value) => value >= 0 && !double.IsNaN(value) && !double.IsInfinity(value),
            propertyChanged: static (panel, _, _) => panel.LayoutChanged?.Invoke(panel, EventArgs.Empty),
            options: BindablePropertyOptions.AffectsMeasure);
    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
    /// <summary>Standard VirtualizingStackPanel.Orientation. Horizontal stacks items left to right and scrolls the owning
    /// list horizontally. Geometry stays in main-axis terms (offsets along the scroll direction); the owning items
    /// control maps it to physical coordinates. Wrap panels lay out rows and ignore it.</summary>
    public static readonly BindableProperty<DrawingVirtualizingStackPanel, Orientation> OrientationProperty =
        BindableProperty<DrawingVirtualizingStackPanel, Orientation>.Create(nameof(Orientation), Orientation.Vertical,
            validateValue: static (_, value) => value is Orientation.Vertical or Orientation.Horizontal,
            propertyChanged: static (panel, _, _) => panel.LayoutChanged?.Invoke(panel, EventArgs.Empty),
            options: BindablePropertyOptions.AffectsMeasure);
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    /// <summary>Standard VirtualizingStackPanel.CacheLength: items within this many viewport lengths before and after the
    /// viewport (along the stacking axis) stay realized, so short scrolls reuse them. 0 (the default) realizes the
    /// viewport plus the owner's item overscan only.</summary>
    public static readonly BindableProperty<DrawingVirtualizingStackPanel, double> CacheLengthProperty =
        BindableProperty<DrawingVirtualizingStackPanel, double>.Create(nameof(CacheLength), 0d,
            validateValue: static (_, value) => value >= 0 && !double.IsNaN(value) && !double.IsInfinity(value),
            propertyChanged: static (panel, _, _) => panel.LayoutChanged?.Invoke(panel, EventArgs.Empty));
    public double CacheLength { get => GetValue(CacheLengthProperty); set => SetValue(CacheLengthProperty, value); }
    /// <summary>Whether this panel stacks horizontally (a wrap panel never does).</summary>
    internal bool IsHorizontalStack => this is not DrawingVirtualizingWrapPanel && Orientation == Orientation.Horizontal;
    public event EventHandler? LayoutChanged;
    protected void NotifyLayoutChanged() => LayoutChanged?.Invoke(this, EventArgs.Empty);
    public virtual double GetTotalExtent(DrawingItemsLayoutContext context)
    {
        var extent = context.GetItemOffset(context.ItemCount) + Math.Max(0, context.ItemCount - 1) * Spacing;
        ObserveSnapContext(context, extent);
        return extent;
    }
    public virtual Rect GetItemBounds(DrawingItemsLayoutContext context, int index)
    {
        // The public callback may even change Spacing while returning an offset.
        // Keep its original reads and evaluation order, not just its final values.
        if (!context.HasStableOffsets)
            return new Rect(0, context.GetItemOffset(index) + index * Spacing,
                context.Viewport.Width, context.GetItemExtent(index));
        return context.GetStackItemBounds(index, Spacing);
    }
    public virtual DrawingItemRange GetRealizationRange(DrawingItemsLayoutContext context)
    {
        if (context.ItemCount == 0 || context.Viewport.Height == 0) return new(0, 0);
        var indexed = context.HasStableOffsets && GetType() == typeof(DrawingVirtualizingStackPanel);
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin(indexed ? "Virtual.Range.Indexed" : "Virtual.Range.Geometry",
            nameof(DrawingVirtualizingStackPanel));
        int Bound(int low, int high, double position, bool byBottom)
        {
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                var bounds = GetItemBounds(context, middle);
                var before = byBottom ? bounds.Bottom <= position : bounds.Top < position;
                if (before) low = middle + 1; else high = middle;
            }
            return low;
        }
        var cache = CacheLength * context.Viewport.Height;
        var top = Math.Max(0, context.VerticalOffset - cache);
        var bottom = context.VerticalOffset + context.Viewport.Height + cache;
        var firstLow = 0; var firstHigh = context.ItemCount;
        var lastLow = 0; var lastHigh = context.ItemCount;
        if (indexed)
        {
            // Both searches share the same midpoint until they diverge near the
            // viewport. Evaluate that immutable interval once, without a cache.
            while (firstLow < firstHigh && firstLow == lastLow && firstHigh == lastHigh)
            {
                var middle = firstLow + (firstHigh - firstLow) / 2;
                var bounds = GetItemBounds(context, middle);
                if (bounds.Bottom <= top) firstLow = middle + 1; else firstHigh = middle;
                if (bounds.Top < bottom) lastLow = middle + 1; else lastHigh = middle;
            }
        }
        var first = Bound(firstLow, firstHigh, top, true);
        var last = Bound(lastLow, lastHigh, bottom, false);
        var start = (int)Math.Max(0, (long)first - context.Overscan);
        var end = (int)Math.Min(context.ItemCount, (long)last + context.Overscan);
        return new(start, Math.Max(0, end - start));
    }
}
