using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBlock
{
    // Text is painted at Point.Zero in the block's local coordinate space.
    private ITextGeometry? CurrentGeometry()
    {
        // VisualRoot is null until the scene is loaded, but an offscreen scene answers queries too.
        if (!HasCurrentArrangement || DrawingAdornerLayer.SceneOf(this) is not { } scene || SnapshotTextLayouts.IsActive) return null;
        // After an offscreen render its layouts are gone. Shape again with the backend the unmounted scene retained.
        if (_layout is null && scene.DetachedTextFeature is { } detached &&
            ResolveTextGeometry(null, detached, DrawingWidth(), false, out _, out _)) InvalidateMeasure();
        if (!HasCurrentArrangement || _layout is not { IsCurrent: true } layout || _refreshNaturalLayout || _metricsChanged ||
            _preparedWidth != DrawingWidth() || !string.Equals(_preparedText, DisplayText, StringComparison.Ordinal))
            return null;
        return layout.TryGetGeometry(out var geometry) ? geometry : null;
    }

    public bool TryHitTestPoint(Point local, out TextHitTestResult hit)
    {
        if (double.IsNaN(local.X) || double.IsNaN(local.Y) || double.IsInfinity(local.X) || double.IsInfinity(local.Y))
            throw new ArgumentOutOfRangeException(nameof(local));
        try
        {
            if (CurrentGeometry() is { } geometry) { hit = geometry.HitTestPoint(local); return true; }
        }
        catch (NotSupportedException) { }
        hit = default;
        return false;
    }

    public bool TryGetCaretBounds(TextCaretPosition position, out Rect bounds)
    {
        if (position.TextPosition > DisplayText.Length) throw new ArgumentOutOfRangeException(nameof(position));
        try
        {
            if (CurrentGeometry() is { } geometry) { bounds = geometry.HitTestTextPosition(position); return true; }
        }
        catch (NotSupportedException) { }
        bounds = default;
        return false;
    }

    public bool TryGetTextRangeBounds(int start, int length, out IReadOnlyList<Rect> bounds)
    {
        if (start < 0 || length < 0 || start > DisplayText.Length - length) throw new ArgumentOutOfRangeException(nameof(start));
        try
        {
            if (CurrentGeometry() is { } geometry) { bounds = geometry.HitTestTextRange(start, length); return true; }
        }
        catch (NotSupportedException) { }
        bounds = Array.Empty<Rect>();
        return false;
    }
}
