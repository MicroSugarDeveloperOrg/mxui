namespace MicroSugar.Mxui;

/// <summary>Shared content-coordinate calculations for native and drawing scroll hosts.</summary>
public static class ScrollViewport
{
    public static bool IsFinite(double value) => !double.IsInfinity(value) && !double.IsNaN(value);

    /// <summary>Validate a finite content rectangle before forwarding offsets to a platform.</summary>
    public static void ValidateBounds(Rect bounds)
    {
        if (!IsFinite(bounds.X) || !IsFinite(bounds.Y) || !IsFinite(bounds.Width) || !IsFinite(bounds.Height) ||
            !IsFinite(bounds.Right) || !IsFinite(bounds.Bottom) || bounds.Width < 0 || bounds.Height < 0)
            throw new ArgumentOutOfRangeException(nameof(bounds));
    }

    /// <summary>Minimum movement to reveal a target; a target covering the entire viewport stays put.</summary>
    public static double VisibleOffset(double offset, double viewport, double start, double end)
    {
        if (!(viewport > 0) || !IsFinite(viewport)) return offset;
        var viewportEnd = offset + viewport;
        if (start < offset && end > viewportEnd) return offset;
        if (start < offset) return end - start > viewport ? end - viewport : start;
        if (end > viewportEnd) return end - start > viewport ? start : end - viewport;
        return offset;
    }
}
