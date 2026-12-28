namespace MicroSugar.Mxui.DrawControls;

/// <summary>One vertical viewport snapshot. Extent offsets exclude panel spacing and use source indexes.
/// Panels calculate geometry only; the ItemsControl owns generation, logical links and recycling.</summary>
public sealed class DrawingItemsLayoutContext
{
    private readonly Func<int, double> _offset;
    // Only framework-owned immutable indexes may reduce/reorder prefix reads.
    // Public callback contexts keep their original callback/geometry behavior.
    internal bool HasStableOffsets { get; }
    public int ItemCount { get; }
    public Size Viewport { get; }
    public double VerticalOffset { get; }
    public int Overscan { get; }
    public DrawingItemsLayoutContext(int itemCount, Size viewport, double verticalOffset, int overscan,
        Func<int, double> itemOffset)
        : this(itemCount, viewport, verticalOffset, overscan, itemOffset, false) { }

    internal DrawingItemsLayoutContext(int itemCount, Size viewport, double verticalOffset, int overscan,
        Func<int, double> itemOffset, bool hasStableOffsets)
    {
        if (itemCount < 0) throw new ArgumentOutOfRangeException(nameof(itemCount));
        if (!Finite(viewport.Width) || !Finite(viewport.Height) || viewport.Width < 0 || viewport.Height < 0)
            throw new ArgumentOutOfRangeException(nameof(viewport));
        if (!Finite(verticalOffset) || verticalOffset < 0) throw new ArgumentOutOfRangeException(nameof(verticalOffset));
        if (overscan < 0) throw new ArgumentOutOfRangeException(nameof(overscan));
        ItemCount = itemCount; Viewport = viewport; VerticalOffset = verticalOffset; Overscan = overscan;
        _offset = itemOffset ?? throw new ArgumentNullException(nameof(itemOffset));
        HasStableOffsets = hasStableOffsets;
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    public double GetItemOffset(int index)
    {
        if (index < 0 || index > ItemCount) throw new ArgumentOutOfRangeException(nameof(index));
        var result = _offset(index);
        if (!Finite(result) || result < 0) throw new InvalidOperationException("Item offsets must be finite and non-negative.");
        return result;
    }
    public double GetItemExtent(int index)
    {
        if (index < 0 || index >= ItemCount) throw new ArgumentOutOfRangeException(nameof(index));
        var result = GetItemOffset(index + 1) - GetItemOffset(index);
        if (!Finite(result) || result <= 0) throw new InvalidOperationException("Item extents must be finite and positive.");
        return result;
    }

    internal Rect GetStackItemBounds(int index, double spacing)
    {
        if (index < 0 || index >= ItemCount) throw new ArgumentOutOfRangeException(nameof(index));
        var offset = GetItemOffset(index);
        var extent = GetItemOffset(index + 1) - offset;
        if (!Finite(extent) || extent <= 0) throw new InvalidOperationException("Item extents must be finite and positive.");
        // Preserve Rect.Bottom's addition order; offset(index+1) + spacing is
        // not necessarily the same at floating point boundaries.
        return new Rect(0, offset + index * spacing, Viewport.Width, extent);
    }
}
