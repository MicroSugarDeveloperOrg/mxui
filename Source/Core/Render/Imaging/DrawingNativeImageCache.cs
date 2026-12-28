namespace MicroSugar.Mxui.Rendering;

/// <summary>UI-thread-only native uploads. Frame leases remain valid after bounded LRU eviction.
/// The budget accounts for native RGBA storage; active frame leases can temporarily exceed it.</summary>
internal sealed class DrawingNativeImageCache<T> : IDisposable where T : class, IDisposable
{
    internal sealed class Entry
    {
        internal readonly DrawingImage Source;
        internal readonly T Value;
        internal readonly long Bytes;
        private int _references = 1;
        internal Entry(DrawingImage source, T value)
        { Source = source; Value = value; Bytes = checked((long)source.PixelWidth * source.PixelHeight * 4); }
        internal void Retain() => _references++;
        internal void Release() { if (--_references == 0) Value.Dispose(); }
    }
    internal sealed class Lease : IDisposable
    {
        private Entry? _entry;
        internal T Value => _entry?.Value ?? throw new ObjectDisposedException(nameof(Lease));
        internal Lease(Entry entry) => _entry = entry;
        public void Dispose() { var entry = _entry; _entry = null; entry?.Release(); }
    }
    private readonly long _budget;
    private long _bytes;
    private bool _disposed;
    private readonly Dictionary<DrawingImage, LinkedListNode<Entry>> _entries = new();
    private readonly LinkedList<Entry> _recent = new();
    internal DrawingNativeImageCache(long budgetBytes = 16L * 1024 * 1024)
    {
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        _budget = budgetBytes;
    }
    internal Lease Acquire(DrawingImage image, Func<DrawingImage, T> create)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingNativeImageCache<T>));
        if (image is null) throw new ArgumentNullException(nameof(image));
        if (create is null) throw new ArgumentNullException(nameof(create));
        if (image.IsTransient) return new Lease(new Entry(image, create(image)));
        if (_entries.TryGetValue(image, out var existing))
        {
            _recent.Remove(existing); _recent.AddLast(existing);
            existing.Value.Retain();
            return new Lease(existing.Value);
        }
        var entry = new Entry(image, create(image));
        if (entry.Bytes > _budget) return new Lease(entry); // Frame-only ownership for oversized images.
        try
        {
            while (_recent.First is { } oldest && _bytes + entry.Bytes > _budget)
            {
                _recent.RemoveFirst(); _entries.Remove(oldest.Value.Source);
                _bytes -= oldest.Value.Bytes;
                oldest.Value.Release();
            }
            _entries.Add(image, _recent.AddLast(entry));
            _bytes += entry.Bytes;
        }
        catch { entry.Release(); throw; }
        entry.Retain();
        return new Lease(entry);
    }
    internal void Clear()
    {
        var entries = _recent.ToArray();
        _entries.Clear(); _recent.Clear(); _bytes = 0;
        List<Exception>? errors = null;
        foreach (var entry in entries)
            try { entry.Release(); } catch (Exception error) { (errors ??= new()).Add(error); }
        if (errors is { Count: 1 }) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(errors[0]).Throw();
        if (errors is { Count: > 1 }) throw new AggregateException(errors);
    }
    public void Dispose() { if (_disposed) return; _disposed = true; Clear(); }
}
