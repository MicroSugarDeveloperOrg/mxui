namespace MicroSugar.Mxui.Rendering;

/// <summary>Bounded scene damage for surfaces that can acquire multiple clips.</summary>
internal sealed class RenderDamageRegion
{
    internal const int MaximumRectangles = 24;
    private readonly Rect[] _rectangles;
    private readonly bool _coalesced;

    private RenderDamageRegion(Rect[] rectangles, Rect bounds, bool coalesced)
    {
        _rectangles = rectangles;
        Bounds = bounds;
        _coalesced = coalesced;
    }

    internal RenderDamageRegion(Rect rectangle) : this([rectangle], rectangle, false) { }
    internal Rect Bounds { get; }
    internal int Count => _rectangles.Length;
    internal IReadOnlyList<Rect> Rectangles => _rectangles;

    internal RenderDamageRegion Add(Rect rectangle)
    {
        if (rectangle.IsEmpty) return this;
        foreach (var existing in _rectangles)
            if (Contains(existing, rectangle)) return this;

        var bounds = Union(Bounds, rectangle);
        if (_coalesced) return new([bounds], bounds, true);

        Span<Rect> retained = stackalloc Rect[MaximumRectangles];
        _rectangles.AsSpan().CopyTo(retained);
        var retainedCount = _rectangles.Length;
        // A merge can intersect a rectangle already visited earlier in the list.
        // Start over after widening so every retained region stays disjoint.
        for (var i = retainedCount - 1; i >= 0;)
        {
            var existing = retained[i];
            if (existing.Right < rectangle.Left || existing.Left > rectangle.Right ||
                existing.Bottom < rectangle.Top || existing.Top > rectangle.Bottom)
            {
                i--;
                continue;
            }
            rectangle = Union(existing, rectangle);
            retained[(i + 1)..retainedCount].CopyTo(retained[i..]);
            retainedCount--;
            i = retainedCount - 1;
        }
        if (retainedCount == MaximumRectangles) return new([bounds], bounds, true);
        retained[retainedCount++] = rectangle;
        return new(retained[..retainedCount].ToArray(), bounds, false);
    }

    internal static Rect AlignToDevicePixels(Rect damage, RenderSurfaceInfo info)
    {
        if (damage.IsEmpty) return Rect.Zero;
        // Include one device pixel of antialiasing coverage ahead of native
        // clipping. A backend with coarser queue units must round outward again.
        static double Clamp(double value, int maximum) => Math.Max(0, Math.Min(value, maximum));
        var left = Clamp(Math.Floor(damage.Left * info.ScaleX) - 1, info.PixelWidth);
        var top = Clamp(Math.Floor(damage.Top * info.ScaleY) - 1, info.PixelHeight);
        var right = Clamp(Math.Ceiling(damage.Right * info.ScaleX) + 1, info.PixelWidth);
        var bottom = Clamp(Math.Ceiling(damage.Bottom * info.ScaleY) + 1, info.PixelHeight);
        return right <= left || bottom <= top ? Rect.Zero : new Rect(left / info.ScaleX, top / info.ScaleY,
            (right - left) / info.ScaleX, (bottom - top) / info.ScaleY);
    }

    internal static bool Covers(IReadOnlyList<Rect> clips, Rect wanted)
    {
        const double tolerance = 1e-6;
        if (wanted.IsEmpty) return true;
        for (var i = 0; i < clips.Count; i++)
            if (Contains(clips[i], wanted, tolerance)) return true;
        if (clips.Count <= 1) return false;

        // Native Cairo can cut a rectangle into adjacent strips. Compare exact
        // coverage without merging an L-shaped clip into its bounding rectangle.
        var capacity = checked(2 * clips.Count + 2);
        var rented = System.Buffers.ArrayPool<double>.Shared.Rent(capacity);
        try { return CoversSortedClips(clips, wanted, rented, tolerance); }
        finally { System.Buffers.ArrayPool<double>.Shared.Return(rented); }
    }

    private static bool CoversSortedClips(IReadOnlyList<Rect> clips, Rect wanted, double[] edges, double tolerance)
    {
        var count = 2;
        edges[0] = wanted.Left;
        edges[1] = wanted.Right;
        for (var i = 0; i < clips.Count; i++)
        {
            var clip = clips[i];
            if (clip.Right <= wanted.Left || clip.Left >= wanted.Right ||
                clip.Bottom <= wanted.Top || clip.Top >= wanted.Bottom) continue;
            edges[count++] = Math.Max(clip.Left, wanted.Left);
            edges[count++] = Math.Min(clip.Right, wanted.Right);
        }
        Array.Sort(edges, 0, count);
        for (var i = 1; i < count; i++)
        {
            var left = edges[i - 1];
            var right = edges[i];
            if (right - left <= tolerance) continue;
            var covered = wanted.Top;
            while (covered < wanted.Bottom - tolerance)
            {
                var next = covered;
                for (var j = 0; j < clips.Count; j++)
                {
                    var clip = clips[j];
                    if (clip.Left <= left + tolerance && clip.Right >= right - tolerance &&
                        clip.Top <= covered + tolerance)
                        next = Math.Max(next, clip.Bottom);
                }
                if (next <= covered) return false;
                covered = next;
            }
        }
        return true;
    }

    internal static Rect Union(Rect a, Rect b)
    {
        var left = Math.Min(a.Left, b.Left);
        var top = Math.Min(a.Top, b.Top);
        return new Rect(left, top, Math.Max(a.Right, b.Right) - left, Math.Max(a.Bottom, b.Bottom) - top);
    }

    internal static Rect Intersect(Rect a, Rect b)
    {
        var left = Math.Max(a.Left, b.Left);
        var top = Math.Max(a.Top, b.Top);
        var right = Math.Min(a.Right, b.Right);
        var bottom = Math.Min(a.Bottom, b.Bottom);
        return left < right && top < bottom ? new Rect(left, top, right - left, bottom - top) : Rect.Zero;
    }

    private static bool Contains(Rect outer, Rect inner, double tolerance = 0)
        => outer.Left <= inner.Left + tolerance && outer.Top <= inner.Top + tolerance &&
           outer.Right >= inner.Right - tolerance && outer.Bottom >= inner.Bottom - tolerance;
}
