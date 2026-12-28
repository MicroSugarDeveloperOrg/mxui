using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Scene-local, bounded cache of immutable decoded pixels. Stream sources are never cached.
/// Call <see cref="Clear"/> when a file or asset changes in place.</summary>
public sealed class DrawingImageCache
{
    private readonly object _gate = new();
    private readonly Dictionary<Key, DrawingImage> _images = new();
    private readonly Queue<Key> _order = new();
    private readonly Dictionary<Key, Pending> _pending = new();
    private long _bytes;
    private long _budgetBytes = 64L * 1024 * 1024;

    public long BudgetBytes
    {
        get { lock (_gate) return _budgetBytes; }
        set
        {
            if (value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
            lock (_gate) { _budgetBytes = value; Evict(); }
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _images.Clear(); _order.Clear(); _bytes = 0;
            // Existing subscribers can finish, but their pre-clear result must not
            // repopulate the cache. A later request starts a fresh load.
            _pending.Clear();
        }
    }

    public bool TryGet(IDrawingImageSourceLoader loader, ImageSource source, int width, int height,
        out DrawingImage? image)
    {
        if (source.Stream is not null) { image = null; return false; }
        lock (_gate) return _images.TryGetValue(new(loader, source, width, height), out image);
    }

    public void Store(IDrawingImageSourceLoader loader, ImageSource source, int width, int height,
        DrawingImage image)
    {
        if (source.Stream is not null) return;
        lock (_gate) StoreCore(new(loader, source, width, height), image);
    }

    private void StoreCore(Key key, DrawingImage image)
    {
        var source = key.Source;
        var size = SizeOf(source, image);
        if (size > _budgetBytes) return;
        if (_images.ContainsKey(key)) return;
        _images.Add(key, image);
        _order.Enqueue(key);
        _bytes += size;
        Evict();
    }

    /// <summary>Join or start one decode for this key. Each returned lease owns one
    /// subscription. Disposing the last lease cancels the loader request; stream sources
    /// intentionally bypass this method because they are cursor-based.</summary>
    public Lease AcquireAsync(IDrawingImageSourceLoader loader, ImageSource source, int width, int height,
        Func<CancellationToken, Task<DrawingImage>> start)
    {
        if (loader is null) throw new ArgumentNullException(nameof(loader));
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (start is null) throw new ArgumentNullException(nameof(start));
        if (source.Stream is not null)
            throw new NotSupportedException("One-shot stream sources cannot join a shared image load.");
        var key = new Key(loader, source, width, height);
        Pending pending;
        lock (_gate)
        {
            if (_pending.TryGetValue(key, out pending!))
            {
                pending.Subscribers++;
                return new Lease(this, key, pending);
            }
            pending = new Pending();
            _pending.Add(key, pending);
        }
        // Invoke application code outside the cache lock. The entry is already visible
        // to another subscriber even when the loader completes synchronously.
        Task<DrawingImage> operation;
        try { operation = start(pending.Cancellation.Token) ??
            throw new InvalidOperationException("The drawing image loader returned no task."); }
        catch (Exception error) { operation = Task.FromException<DrawingImage>(error); }
        _ = FinishAsync(key, pending, operation);
        return new Lease(this, key, pending);
    }

    private async Task FinishAsync(Key key, Pending pending, Task<DrawingImage> operation)
    {
        try
        {
            var image = await operation.ConfigureAwait(false) ??
                throw new InvalidOperationException("The drawing image loader returned null.");
            lock (_gate)
            {
                if (_pending.TryGetValue(key, out var current) && ReferenceEquals(current, pending))
                {
                    _pending.Remove(key);
                    StoreCore(key, image);
                }
            }
            pending.Completion.TrySetResult(image);
        }
        catch (Exception error)
        {
            lock (_gate)
                if (_pending.TryGetValue(key, out var current) && ReferenceEquals(current, pending))
                    _pending.Remove(key);
            pending.Completion.TrySetException(error);
        }
        finally { pending.Cancellation.Dispose(); }
    }

    private void Release(Key key, Pending pending)
    {
        var cancel = false;
        lock (_gate)
        {
            if (--pending.Subscribers == 0)
            {
                if (_pending.TryGetValue(key, out var current) && ReferenceEquals(current, pending))
                    _pending.Remove(key);
                cancel = !pending.Completion.Task.IsCompleted;
            }
        }
        if (cancel)
        {
            try { pending.Cancellation.Cancel(); }
            catch (AggregateException) { }
            catch (ObjectDisposedException) { }
        }
    }

    internal sealed class Pending
    {
        internal readonly CancellationTokenSource Cancellation = new();
        internal readonly TaskCompletionSource<DrawingImage> Completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Subscribers = 1;
    }

    public sealed class Lease : IDisposable
    {
        private readonly DrawingImageCache _owner;
        private readonly Key _key;
        private readonly Pending _pending;
        private int _disposed;

        internal Lease(DrawingImageCache owner, Key key, Pending pending)
        { _owner = owner; _key = key; _pending = pending; }

        public Task<DrawingImage> Task => _pending.Completion.Task;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _owner.Release(_key, _pending);
        }
    }

    private void Evict()
    {
        while (_bytes > _budgetBytes && _order.Count > 0)
        {
            var key = _order.Dequeue();
            if (_images.TryGetValue(key, out var image))
            {
                _images.Remove(key);
                _bytes -= SizeOf(key.Source, image);
            }
        }
    }

    private static long SizeOf(ImageSource source, DrawingImage image)
        => (long)image.PixelWidth * image.PixelHeight * 4 + (source.ByteLength ?? 0);

    internal readonly struct Key(IDrawingImageSourceLoader loader, ImageSource source, int width, int height)
        : IEquatable<Key>
    {
        public bool Equals(Key other) => ReferenceEquals(loader, other.Loader) && source == other.Source &&
            width == other.Width && height == other.Height;
        public override bool Equals(object? obj) => obj is Key other && Equals(other);
        public override int GetHashCode()
        {
            unchecked { return (((RuntimeHelpers.GetHashCode(loader) * 397) ^ source.GetHashCode()) * 397 ^ width) * 397 ^ height; }
        }
        public IDrawingImageSourceLoader Loader => loader;
        public ImageSource Source => source;
        public int Width => width;
        public int Height => height;
    }
}
