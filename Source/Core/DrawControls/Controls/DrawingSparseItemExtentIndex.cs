namespace MicroSugar.Mxui.DrawControls;

/// <summary>Default item extent plus sorted exceptions; storage is proportional to exceptions.</summary>
internal class DrawingSparseItemExtentIndex
{
    private readonly int[] _indices;
    private readonly double[] _prefixDeltas;
    private readonly double _defaultExtent;
    private static readonly double[] EmptyDeltas = [0d];

    internal int Count { get; }
    internal virtual double TotalExtent { get; }

    protected DrawingSparseItemExtentIndex(int count, double defaultExtent)
    {
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (double.IsNaN(defaultExtent) || double.IsInfinity(defaultExtent) || defaultExtent <= 0)
            throw new ArgumentOutOfRangeException(nameof(defaultExtent));
        Count = count;
        _defaultExtent = defaultExtent;
        _indices = Array.Empty<int>(); _prefixDeltas = EmptyDeltas;
        var baseline = count * defaultExtent;
        if (double.IsInfinity(baseline))
            throw new InvalidOperationException("The estimated total item extent must be finite.");
        TotalExtent = baseline;
    }

    internal DrawingSparseItemExtentIndex(int count, double defaultExtent,
        IReadOnlyDictionary<int, double> overrides) : this(count, defaultExtent)
    {
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Virtual.Estimate.Index", nameof(DrawingSparseItemExtentIndex));
        if (overrides is null) throw new ArgumentNullException(nameof(overrides));
        var baseline = count * defaultExtent;

        var sorted = overrides.OrderBy(entry => entry.Key).ToArray();
        _indices = new int[sorted.Length];
        _prefixDeltas = new double[sorted.Length + 1];
        for (var position = 0; position < sorted.Length; position++)
        {
            var entry = sorted[position];
            if (entry.Key < 0 || entry.Key >= count)
                throw new ArgumentOutOfRangeException(nameof(overrides), "An overridden index is outside the source.");
            if (double.IsNaN(entry.Value) || double.IsInfinity(entry.Value) || entry.Value <= 0)
                throw new ArgumentOutOfRangeException(nameof(overrides), "Each item extent must be finite and positive.");
            _indices[position] = entry.Key;
            _prefixDeltas[position + 1] = _prefixDeltas[position] + entry.Value - defaultExtent;
            if (double.IsInfinity(_prefixDeltas[position + 1]))
                throw new InvalidOperationException("The total item extent must be finite.");
        }
        TotalExtent = baseline + _prefixDeltas[sorted.Length];
        if (double.IsNaN(TotalExtent) || double.IsInfinity(TotalExtent) || TotalExtent < 0)
            throw new InvalidOperationException("The total item extent must be finite and non-negative.");
    }

    internal virtual double GetOffset(int index)
    {
        if (index < 0 || index > Count) throw new ArgumentOutOfRangeException(nameof(index));
        var position = Array.BinarySearch(_indices, index);
        if (position < 0) position = ~position;
        return index * _defaultExtent + _prefixDeltas[position];
    }

    /// <summary>Largest item boundary at or before the offset.</summary>
    internal int FindFirst(double offset)
    {
        var low = 0; var high = Count;
        while (low < high)
        {
            var middle = low + (int)(((long)high - low + 1) / 2);
            if (GetOffset(middle) <= offset) low = middle;
            else high = middle - 1;
        }
        return low;
    }

    /// <summary>First item boundary at or after the offset.</summary>
    internal int FindLast(double offset)
    {
        var low = 0; var high = Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (GetOffset(middle) < offset) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    /// <summary>Run the existing inclusive/exclusive searches together. Immutable
    /// snapshots can share a prefix read when both searches visit the same boundary.</summary>
    internal void FindViewportBounds(double top, double bottom, out int first, out int last)
    {
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Virtual.Range.Sparse", nameof(DrawingSparseItemExtentIndex));
        var firstLow = 0; var firstHigh = Count;
        var lastLow = 0; var lastHigh = Count;
        while (firstLow < firstHigh || lastLow < lastHigh)
        {
            var findFirst = firstLow < firstHigh; var findLast = lastLow < lastHigh;
            var firstMiddle = firstLow + (int)(((long)firstHigh - firstLow + 1) / 2);
            var lastMiddle = lastLow + (lastHigh - lastLow) / 2;
            var firstOffset = findFirst ? GetOffset(firstMiddle) : 0;
            var lastOffset = !findLast ? 0 : findFirst && firstMiddle == lastMiddle ? firstOffset : GetOffset(lastMiddle);
            if (findFirst)
            {
                if (firstOffset <= top) firstLow = firstMiddle; else firstHigh = firstMiddle - 1;
            }
            if (findLast)
            {
                if (lastOffset < bottom) lastLow = lastMiddle + 1; else lastHigh = lastMiddle;
            }
        }
        first = firstLow; last = lastLow;
    }
}
