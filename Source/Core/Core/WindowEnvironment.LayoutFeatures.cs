namespace MicroSugar.Mxui;

/// <summary>Axis of a window division. A vertical division separates left and right.</summary>
public enum WindowDivisionAxis { Horizontal, Vertical }

/// <summary>A folding posture when the platform reports one directly.</summary>
public enum WindowFoldPosture { Flat, HalfOpened }

/// <summary>Platform-observed geometry in window-local logical units. A division may have zero thickness.</summary>
public readonly record struct WindowLayoutFeature(Rect Bounds, WindowDivisionAxis? Division = null,
    bool IsOccluding = false, WindowFoldPosture? Posture = null)
{
    /// <summary>Reserve the complete division frame, including platform-supplied interaction margins.</summary>
    public bool ReserveDivisionBounds { get; init; }
}

public readonly partial struct WindowEnvironmentSnapshot
{
    /// <summary>The platform reports a horizontal division in a partially folded window.</summary>
    public bool IsHorizontallyHalfOpened => LayoutFeatures?.Any(feature =>
        feature is { Division: WindowDivisionAxis.Horizontal, Posture: WindowFoldPosture.HalfOpened }) == true;

    public WindowEnvironmentSnapshot WithLayoutFeatures(IReadOnlyList<WindowLayoutFeature> features)
    {
        if (features is null) throw new ArgumentNullException(nameof(features));
        var copy = new WindowLayoutFeature[features.Count];
        for (var i = 0; i < copy.Length; i++)
        {
            var feature = features[i];
            Validate(feature.Bounds, nameof(features));
            copy[i] = feature;
        }
        return new(this, Array.AsReadOnly(copy));
    }

    private WindowEnvironmentSnapshot(WindowEnvironmentSnapshot source, IReadOnlyList<WindowLayoutFeature> features)
        : this(source.WindowBounds, source.ContentBounds, source.SafeAreaInsets, source.VisibleBounds,
            source.InputPaneOcclusion, source.IsInputPaneVisible)
    {
        _inputPaneOcclusions = source._inputPaneOcclusions;
        LayoutFeatures = features;
    }

    internal bool HasSameLayoutFeatures(WindowEnvironmentSnapshot other)
    {
        if (ReferenceEquals(LayoutFeatures, other.LayoutFeatures)) return true;
        if (LayoutFeatures is not { } a || other.LayoutFeatures is not { } b || a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
            if (a[i] != b[i]) return false;
        return true;
    }

    private static int HashFeatures(int hash, IReadOnlyList<WindowLayoutFeature> features)
    {
        unchecked
        {
            hash = hash * 397 ^ features.Count;
            foreach (var feature in features) hash = hash * 397 ^ feature.GetHashCode();
            return hash;
        }
    }

    /// <summary>Selects a rectangular part of a content-local viewport that does not cross a division or occlusion.
    /// Prefers the region containing or nearest the preferred point, then the largest region.</summary>
    public Rect GetUsableContentRegion(Rect viewport, Point? preferred = null)
    {
        if (LayoutFeatures is not { Count: > 0 } features || ContentBounds is not { } content || viewport.IsEmpty)
            return viewport;
        var regions = new HashSet<Rect> { viewport };
        foreach (var feature in features)
        {
            if (feature.Division is null && !feature.IsOccluding) continue;
            var obstacle = feature.Bounds.Offset(-content.X, -content.Y);
            var next = new HashSet<Rect>();
            foreach (var region in regions) SplitRegion(region, obstacle, feature, next);
            if (next.Count == 0) return Rect.Zero;
            regions = next;
        }

        return SelectRegion(regions, preferred);
    }

    internal static Rect AvoidOcclusions(Rect viewport, IReadOnlyList<Rect> occlusions, Point? preferred)
    {
        HashSet<Rect>? regions = null;
        foreach (var obstacle in occlusions)
        {
            if (Intersect(viewport, obstacle).IsEmpty) continue;
            var next = new HashSet<Rect>();
            if (regions is null) SplitRegion(viewport, obstacle, new(obstacle, IsOccluding: true), next);
            else
                foreach (var region in regions) SplitRegion(region, obstacle, new(obstacle, IsOccluding: true), next);
            if (next.Count == 0) return new Rect(viewport.X, viewport.Y, 0, 0);
            regions = next;
        }

        return regions is null ? viewport : SelectRegion(regions, preferred);
    }

    private static Rect SelectRegion(HashSet<Rect> regions, Point? preferred)
    {
        var best = Rect.Zero;
        var bestDistance = double.PositiveInfinity;
        foreach (var region in regions)
        {
            var distance = preferred is { } point ? DistanceSquared(region, point) : 0d;
            if (distance < bestDistance || distance == bestDistance &&
                (region.Width * region.Height > best.Width * best.Height ||
                 region.Width * region.Height == best.Width * best.Height &&
                 (region.Top < best.Top || region.Top == best.Top && region.Left < best.Left)))
            { best = region; bestDistance = distance; }
        }
        return best;
    }

    private static void SplitRegion(Rect region, Rect obstacle, WindowLayoutFeature feature, HashSet<Rect> next)
    {
        void Add(double x, double y, double right, double bottom)
        {
            if (right > x && bottom > y) next.Add(new Rect(x, y, right - x, bottom - y));
        }

        var reserveThickness = feature.IsOccluding || feature.ReserveDivisionBounds;
        if (feature.Division == WindowDivisionAxis.Vertical &&
            obstacle.Bottom > region.Top && obstacle.Top < region.Bottom)
        {
            var split = obstacle.Left + obstacle.Width / 2;
            Add(region.Left, region.Top, Math.Min(reserveThickness ? obstacle.Left : split, region.Right), region.Bottom);
            Add(Math.Max(reserveThickness ? obstacle.Right : split, region.Left), region.Top, region.Right, region.Bottom);
            return;
        }
        if (feature.Division == WindowDivisionAxis.Horizontal &&
            obstacle.Right > region.Left && obstacle.Left < region.Right)
        {
            var split = obstacle.Top + obstacle.Height / 2;
            Add(region.Left, region.Top, region.Right, Math.Min(reserveThickness ? obstacle.Top : split, region.Bottom));
            Add(region.Left, Math.Max(reserveThickness ? obstacle.Bottom : split, region.Top), region.Right, region.Bottom);
            return;
        }

        var intersection = feature.IsOccluding ? Intersect(region, obstacle) : Rect.Zero;
        if (intersection.IsEmpty)
        {
            next.Add(region);
            return;
        }
        Add(region.Left, region.Top, region.Right, intersection.Top);
        Add(region.Left, intersection.Bottom, region.Right, region.Bottom);
        Add(region.Left, region.Top, intersection.Left, region.Bottom);
        Add(intersection.Right, region.Top, region.Right, region.Bottom);
    }

    private static double DistanceSquared(Rect region, Point point)
    {
        var horizontal = Math.Max(0, Math.Max(region.Left - point.X, point.X - region.Right));
        var vertical = Math.Max(0, Math.Max(region.Top - point.Y, point.Y - region.Bottom));
        return horizontal * horizontal + vertical * vertical;
    }
}
