using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional native rounded-rectangle fast path. False means unsupported geometry/brush;
/// the caller uses its normal path fallback. Implementations must not draw before returning false.</summary>
public interface IRoundedRectangleDrawingContext : IDrawingContext
{
    bool TryFillRoundedRectangle(Rect bounds, CornerRadius corners, Brush brush);
    bool TryStrokeRoundedRectangle(Rect bounds, CornerRadius corners, Color color, double width);
}

/// <summary>Optional native rounded-rectangle clipping fast path. False means unsupported geometry;
/// the caller uses its normal ClipPath fallback without emitting partial state.</summary>
public interface IRoundedRectangleClipDrawingContext : IDrawingContext
{
    bool TryClipRoundedRectangle(Rect bounds, CornerRadius corners);
}

public static class DrawingRoundedRectangle
{
    // Backend-independent immutable fallback geometry. No controls, brushes, native handles
    // or subscriptions are retained. Each drawing thread keeps at most 256 small paths.
    [ThreadStatic] private static PathCache? _paths;

    public static DrawingPath GetPath(Rect bounds, CornerRadius corners)
        => (_paths ??= new PathCache()).Get(bounds, corners);

    public static void ClipOrPath(IDrawingContext context, Rect bounds, CornerRadius corners, DrawingPath? fallbackPath = null)
    {
        if (context is IRoundedRectangleClipDrawingContext native && native.TryClipRoundedRectangle(bounds, corners))
            return;
        ((IPathClipDrawingContext)context).ClipPath(fallbackPath ?? GetPath(bounds, corners));
    }

    private sealed class PathCache
    {
        private readonly Dictionary<(Rect Bounds, CornerRadius Corners), LinkedListNode<Entry>> _entries = new();
        private readonly LinkedList<Entry> _lru = new();
        private readonly struct Entry((Rect Bounds, CornerRadius Corners) key, DrawingPath path)
        {
            internal readonly (Rect Bounds, CornerRadius Corners) Key = key;
            internal readonly DrawingPath Path = path;
        }
        internal DrawingPath Get(Rect bounds, CornerRadius corners)
        {
            var key = (bounds, corners);
            if (_entries.TryGetValue(key, out var node))
            { _lru.Remove(node); _lru.AddLast(node); return node.Value.Path; }
            // Builder validates before a cache entry exists. Corner ordering, negative
            // clamping and pair normalization remain exactly the ordinary path semantics.
            var path = new DrawingPathBuilder().AddRoundedRectangle(bounds, corners).Build();
            if (_entries.Count == 256)
            { var oldest = _lru.First!; _entries.Remove(oldest.Value.Key); _lru.RemoveFirst(); }
            _entries.Add(key, _lru.AddLast(new Entry(key, path)));
            return path;
        }
    }

    /// <summary>Same nonnegative/clamped uniform radius as DrawingPathBuilder. Non-uniform
    /// corners are deliberately not approximated by a uniform native round rectangle.</summary>
    public static bool TryResolveUniform(Rect bounds, CornerRadius corners, out double radius)
    {
        if (!Finite(bounds.X) || !Finite(bounds.Y) || !Finite(bounds.Width) || !Finite(bounds.Height) ||
            !Finite(bounds.Right) || !Finite(bounds.Bottom) || bounds.Width < 0 || bounds.Height < 0)
            throw new ArgumentOutOfRangeException(nameof(bounds));
        if (!Finite(corners.TopLeft) || !Finite(corners.TopRight) || !Finite(corners.BottomLeft) || !Finite(corners.BottomRight) || !Finite(corners.TopLeftY) || !Finite(corners.TopRightY) || !Finite(corners.BottomLeftY) || !Finite(corners.BottomRightY))
            throw new ArgumentOutOfRangeException(nameof(corners));
        var first = Math.Max(0, corners.TopLeft);
        radius = 0;
        if (corners.IsElliptical) return false;
        if (first != Math.Max(0, corners.TopRight) || first != Math.Max(0, corners.BottomLeft) || first != Math.Max(0, corners.BottomRight)) return false;
        radius = Math.Min(first, Math.Min(bounds.Width, bounds.Height) / 2);
        return true;
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
