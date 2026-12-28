using System.Diagnostics;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Cumulative, per-surface effect measurements. Tick values use Stopwatch.Frequency.</summary>
public readonly struct DrawingRasterEffectStatistics
{
    public long Captures { get; }
    public long CapturedPixels { get; }
    public long FilteredPixels { get; }
    public long CaptureTicks { get; }
    public long FilterTicks { get; }
    public long CompositeTicks { get; }
    public long CacheHits { get; }
    public long CacheMisses { get; }
    public DrawingRasterEffectStatistics(long captures, long capturedPixels, long filteredPixels,
        long captureTicks, long filterTicks, long compositeTicks, long cacheHits, long cacheMisses)
    {
        Captures = captures; CapturedPixels = capturedPixels; FilteredPixels = filteredPixels;
        CaptureTicks = captureTicks; FilterTicks = filterTicks; CompositeTicks = compositeTicks;
        CacheHits = cacheHits; CacheMisses = cacheMisses;
    }
}

/// <summary>Per-surface, bounded cache of immutable filtered pixel snapshots.</summary>
public sealed class DrawingRasterEffectCache
{
    private sealed class Entry
    {
        public DrawingImage Source = null!;
        public DrawingRasterEffectResult Result = null!;
        public int Width, Height, Kind, OffsetX, OffsetY;
        public long SigmaBits, SigmaYBits, Budget;
        public Color Color;
        public ulong Hash;
        public long Bytes;
    }

    private readonly LinkedList<Entry> _entries = new();
    private long _bytes;
    // Each cache has the same bounded budget; keyed results retain no controls or native handles.
    internal DrawingKeyedEffectCache KeyedLayers { get; }
    public long CapacityBytes { get; }
    public long HitCount { get; private set; }
    public long MissCount { get; private set; }
    public long FilterTicks { get; private set; }
    public long CaptureTicks { get; private set; }
    public long CompositeTicks { get; private set; }
    public long Captures { get; private set; }
    public long CapturedPixels { get; private set; }
    public long FilteredPixels { get; private set; }
    public DrawingRasterEffectStatistics Statistics => new(Captures, CapturedPixels,
        FilteredPixels, CaptureTicks, FilterTicks, CompositeTicks, HitCount, MissCount);

    /// <summary>Record one native layer readback and transparent-margin trim.</summary>
    public void RecordCapture(int layerPixels, int filteredPixels, long ticks)
    {
        Captures++;
        CapturedPixels += layerPixels;
        FilteredPixels += filteredPixels;
        CaptureTicks += ticks;
    }
    /// <summary>Record native image upload and compositing.</summary>
    public void RecordComposite(long ticks) => CompositeTicks += ticks;
    internal void RecordRetainedHit() => HitCount++;

    public DrawingRasterEffectCache(long capacityBytes = 16L * 1024 * 1024)
    {
        if (capacityBytes <= 0) throw new ArgumentOutOfRangeException(nameof(capacityBytes));
        CapacityBytes = capacityBytes;
        KeyedLayers = new DrawingKeyedEffectCache(static _ => { }, capacityBytes);
    }

    /// <summary>Release retained pixel snapshots without resetting cumulative statistics.</summary>
    public void Clear() { _entries.Clear(); _bytes = 0; KeyedLayers.Clear(); }

    public DrawingRasterEffectResult Blur(DrawingImage source, double sigmaPixels, long budgetBytes)
        => Blur(source, sigmaPixels, sigmaPixels, budgetBytes);

    /// <summary>Blur with separate horizontal and vertical device-pixel deviations
    /// (see <see cref="DrawingRasterEffectSpace"/>).</summary>
    internal DrawingRasterEffectResult Blur(DrawingImage source, double sigmaX, double sigmaY, long budgetBytes)
        => GetOrAdd(source, 0, sigmaX, sigmaY, 0, 0, default, budgetBytes,
            () => DrawingRasterEffects.Blur(source, sigmaX, sigmaY, budgetBytes));

    public DrawingRasterEffectResult DropShadow(DrawingImage source, double sigmaPixels,
        int offsetX, int offsetY, Color color, long budgetBytes)
        => DropShadow(source, sigmaPixels, sigmaPixels, offsetX, offsetY, color, budgetBytes);

    /// <summary>Drop shadow with separate horizontal and vertical device-pixel deviations.</summary>
    internal DrawingRasterEffectResult DropShadow(DrawingImage source, double sigmaX, double sigmaY,
        int offsetX, int offsetY, Color color, long budgetBytes)
        => GetOrAdd(source, 1, sigmaX, sigmaY, offsetX, offsetY, color, budgetBytes,
            () => DrawingRasterEffects.DropShadow(source, sigmaX, sigmaY, offsetX, offsetY, color, budgetBytes));

    private DrawingRasterEffectResult GetOrAdd(DrawingImage source, int kind, double sigma, double sigmaY,
        int offsetX, int offsetY, Color color, long budget, Func<DrawingRasterEffectResult> compute)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        // Validation remains in the shared kernel, including on a cache hit.
        if (double.IsNaN(sigma) || double.IsInfinity(sigma) || sigma < 0 ||
            sigma > DrawingRasterEffects.MaximumSigmaPixels) throw new ArgumentOutOfRangeException(nameof(sigma));
        if (double.IsNaN(sigmaY) || double.IsInfinity(sigmaY) || sigmaY < 0 ||
            sigmaY > DrawingRasterEffects.MaximumSigmaPixels) throw new ArgumentOutOfRangeException(nameof(sigmaY));
        if (budget <= 0) throw new ArgumentOutOfRangeException(nameof(budget));
        var sigmaBits = BitConverter.DoubleToInt64Bits(sigma);
        var sigmaYBits = BitConverter.DoubleToInt64Bits(sigmaY);
        // 快速路径：同一 DrawingImage 实例 + 参数全同 ⇒ 直接命中。稳态下每帧重查
        // 都是同一实例（图像不可变），免去原实现每次 O(像素数) 的全量 FNV-1a 哈希
        // 与全字节比较。像素哈希只在不同实例间的内容比对时才计算。
        for (var node = _entries.First; node is not null; node = node.Next)
        {
            var entry = node.Value;
            if (ReferenceEquals(entry.Source, source) &&
                entry.Width == source.PixelWidth && entry.Height == source.PixelHeight &&
                entry.Kind == kind && entry.SigmaBits == sigmaBits && entry.SigmaYBits == sigmaYBits &&
                entry.OffsetX == offsetX && entry.OffsetY == offsetY &&
                entry.Color == color && entry.Budget == budget)
            {
                HitCount++;
                _entries.Remove(node);
                _entries.AddFirst(node);
                return entry.Result;
            }
        }
        var pixels = source.PixelsForReadOnlyUse;
        var hash = Hash(pixels);
        for (var node = _entries.First; node is not null; node = node.Next)
        {
            var entry = node.Value;
            if (entry.Hash != hash || entry.Width != source.PixelWidth ||
                entry.Height != source.PixelHeight || entry.Kind != kind ||
                entry.SigmaBits != sigmaBits || entry.SigmaYBits != sigmaYBits || entry.OffsetX != offsetX ||
                entry.OffsetY != offsetY || entry.Color != color || entry.Budget != budget ||
                !Equal(entry.Source.PixelsForReadOnlyUse, pixels)) continue;
            HitCount++;
            _entries.Remove(node);
            _entries.AddFirst(node);
            return entry.Result;
        }
        MissCount++;
        var start = Stopwatch.GetTimestamp();
        var result = compute();
        FilterTicks += Stopwatch.GetTimestamp() - start;
        var bytes = checked((long)pixels.Length + (long)result.Image.PixelWidth * result.Image.PixelHeight * 4);
        if (bytes > CapacityBytes) return result;
        while (_entries.Last is not null && _bytes + bytes > CapacityBytes)
        {
            _bytes -= _entries.Last.Value.Bytes;
            _entries.RemoveLast();
        }
        _entries.AddFirst(new Entry
        {
            Source = source, Result = result, Width = source.PixelWidth, Height = source.PixelHeight,
            Kind = kind, SigmaBits = sigmaBits, SigmaYBits = sigmaYBits, OffsetX = offsetX, OffsetY = offsetY,
            Color = color, Budget = budget, Hash = hash, Bytes = bytes
        });
        _bytes += bytes;
        return result;
    }

    private static ulong Hash(byte[] pixels)
    {
        var hash = 14695981039346656037UL;
        foreach (var pixel in pixels) { hash ^= pixel; hash = unchecked(hash * 1099511628211UL); }
        return hash;
    }
    private static bool Equal(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }
}
