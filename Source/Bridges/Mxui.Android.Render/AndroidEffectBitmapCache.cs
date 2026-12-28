using global::Android.Graphics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Android.Rendering;

/// <summary>Bounded native representations of immutable effect results, shared across frames.</summary>
internal sealed class AndroidEffectBitmapCache : IDisposable
{
    private sealed class Entry
    {
        public required DrawingImage Image;
        public required Bitmap Bitmap;
        public required long Bytes;
    }

    private readonly Dictionary<DrawingImage, LinkedListNode<Entry>> _entries = new();
    private readonly LinkedList<Entry> _lru = new();
    private readonly long _capacityBytes;
    private long _bytes;

    public AndroidEffectBitmapCache(long capacityBytes = 16L * 1024 * 1024)
    {
        if (capacityBytes <= 0) throw new ArgumentOutOfRangeException(nameof(capacityBytes));
        _capacityBytes = capacityBytes;
    }

    // Oversized results stay session-owned so the host never retains an unbounded bitmap.
    public Bitmap? GetOrAdd(DrawingImage image, Func<DrawingImage, Bitmap> create)
    {
        if (image is null) throw new ArgumentNullException(nameof(image));
        if (create is null) throw new ArgumentNullException(nameof(create));
        var bytes = checked((long)image.PixelWidth * image.PixelHeight * 4);
        if (bytes > _capacityBytes) return null;
        if (_entries.TryGetValue(image, out var existing))
        {
            _lru.Remove(existing);
            _lru.AddFirst(existing);
            return existing.Value.Bitmap;
        }

        // Create before evicting: a failed upload must leave existing entries usable.
        var bitmap = create(image);
        try
        {
            while (_lru.Last is { } last && _bytes + bytes > _capacityBytes)
            {
                _lru.RemoveLast();
                _entries.Remove(last.Value.Image);
                _bytes -= last.Value.Bytes;
                last.Value.Bitmap.Dispose();
            }
            var entry = new Entry { Image = image, Bitmap = bitmap, Bytes = bytes };
            var node = _lru.AddFirst(entry);
            _entries.Add(image, node);
            _bytes += bytes;
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    public void Clear()
    {
        try { DrawingSessionCleanup.DisposeAll(_lru.Select(entry => entry.Bitmap)); }
        finally
        {
            _entries.Clear();
            _lru.Clear();
            _bytes = 0;
        }
    }

    public void Dispose() => Clear();
}
