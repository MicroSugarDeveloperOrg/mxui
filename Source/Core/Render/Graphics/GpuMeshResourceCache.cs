using System.Diagnostics;

namespace MicroSugar.Mxui.Rendering;
/// <summary>Optional counters for the owning pipeline, independent of 2D images/glyphs.
/// Timings measure CPU resource upload calls and command encoding, not GPU completion.</summary>
public interface IGpuMeshDiagnosticsFeature : IRenderSurfaceFeature
{
    GpuMeshUploadDiagnostics MeshDiagnostics { get; }
}

public sealed class GpuMeshUploadDiagnostics
{
    public long GeometryUploads { get; internal set; }
    public long TextureUploads { get; internal set; }
    public long UploadedBytes { get; internal set; }
    public long CacheHits { get; internal set; }
    public long Evictions { get; internal set; }
    public long ResidentBytes { get; internal set; }
    public int ResidentResources { get; internal set; }
    public TimeSpan LastUploadDuration { get; internal set; }
    public TimeSpan LastEncodeDuration { get; private set; }

    public GpuMeshUploadDiagnostics(long geometryUploads = 0, long textureUploads = 0, long uploadedBytes = 0, long cacheHits = 0, long evictions = 0, long residentBytes = 0, int residentResources = 0, double decodeMilliseconds = 0, double uploadMilliseconds = 0, double encodeMilliseconds = 0)
    {
        GeometryUploads = geometryUploads;
        TextureUploads = textureUploads;
        UploadedBytes = uploadedBytes;
        CacheHits = cacheHits;
        Evictions = evictions;
        ResidentBytes = residentBytes;
        ResidentResources = residentResources;
        LastDecodeDuration = TimeSpan.FromMilliseconds(decodeMilliseconds);
        LastUploadDuration = TimeSpan.FromMilliseconds(uploadMilliseconds);
        LastEncodeDuration = TimeSpan.FromMilliseconds(encodeMilliseconds);
    }

    public TimeSpan LastDecodeDuration { get; private set; }

    private long _began;
    public void BeginFrame()
    {
        _began = Stopwatch.GetTimestamp();
        LastUploadDuration = TimeSpan.Zero;
    }

    public void EndFrame()
    {
        var total = TimeSpan.FromSeconds((double)(Stopwatch.GetTimestamp() - _began) / Stopwatch.Frequency);
        LastEncodeDuration = total > LastUploadDuration ? total - LastUploadDuration : TimeSpan.Zero;
    }
}

public enum GpuMeshResourceKind
{
    Geometry,
    Texture
}

/// <summary>Device-thread LRU for owned native resources. Instantiate per pipeline/device generation.
/// Evicted immutable storage may still be retained by the native ordered queue; never overwrite it.
/// Limits account for requested native payload bytes, excluding driver/managed overhead.</summary>
public sealed class GpuMeshResourceCache<T> : IDisposable where T : class, IDisposable
{
    /// <summary>Detach immutable native resources on the device thread for
    /// deferred destruction by an explicitly coordinated context owner.</summary>
    public IReadOnlyList<T> DetachResources()
    {
        Check();
        var resources = _lru.Select(entry => entry.Resource).ToArray();
        Clear(false);
        return resources;
    }
    public const long DefaultByteBudget = 32L * 1024 * 1024;
    public const int DefaultResourceLimit = 1024;
    private sealed class Entry(long id, long bytes, T resource)
    {
        internal readonly long Id = id, Bytes = bytes;
        internal readonly T Resource = resource;
    }

    private readonly Dictionary<long, LinkedListNode<Entry>> _items = new();
    private readonly LinkedList<Entry> _lru = new();
    private readonly long _budget;
    private readonly int _limit, _thread = Environment.CurrentManagedThreadId;
    private readonly GpuMeshResourceKind _kind;
    private readonly GpuMeshUploadDiagnostics _diagnostics;
    private long _bytes;
    private bool _disposed;
    public GpuMeshResourceCache(GpuMeshResourceKind kind, GpuMeshUploadDiagnostics diagnostics, long byteBudget = DefaultByteBudget, int resourceLimit = DefaultResourceLimit)
    {
        if (byteBudget <= 0 || resourceLimit <= 0)
            throw new ArgumentOutOfRangeException(nameof(byteBudget));
        if (kind != GpuMeshResourceKind.Geometry && kind != GpuMeshResourceKind.Texture)
            throw new ArgumentOutOfRangeException(nameof(kind));
        _kind = kind;
        _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        _budget = byteBudget;
        _limit = resourceLimit;
    }

    private void Check()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(GpuMeshResourceCache<T>));
        if (_thread != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Use the owning device thread.");
    }

    public T GetOrCreate(long identity, long bytes, Func<T> create)
    {
        Check();
        if (identity < 0 || bytes <= 0 || bytes > _budget)
            throw new ArgumentOutOfRangeException(nameof(bytes));
        if (create is null)
            throw new ArgumentNullException(nameof(create));
        if (_items.TryGetValue(identity, out var node))
        {
            if (node.Value.Bytes != bytes)
                throw new InvalidOperationException("Immutable resource identity was reused with a different size.");
            _lru.Remove(node);
            _lru.AddLast(node);
            _diagnostics.CacheHits++;
            return node.Value.Resource;
        }

        while (_items.Count >= _limit || bytes > _budget - _bytes)
            Remove(_lru.First!, true, true);
        var start = Stopwatch.GetTimestamp();
        T resource;
        try
        {
            resource = create() ?? throw new InvalidOperationException("Resource factory returned null.");
        }
        finally
        {
            _diagnostics.LastUploadDuration += TimeSpan.FromSeconds((double)(Stopwatch.GetTimestamp() - start) / Stopwatch.Frequency);
        }

        try
        {
            node = new(new(identity, bytes, resource));
            _items.Add(identity, node);
            _lru.AddLast(node);
        }
        catch
        {
            resource.Dispose();
            throw;
        }

        _bytes += bytes;
        _diagnostics.ResidentBytes += bytes;
        _diagnostics.ResidentResources++;
        _diagnostics.UploadedBytes += bytes;
        if (_kind == GpuMeshResourceKind.Geometry)
            _diagnostics.GeometryUploads++;
        else
            _diagnostics.TextureUploads++;
        return resource;
    }

    private void Remove(LinkedListNode<Entry> node, bool dispose, bool eviction)
    {
        _items.Remove(node.Value.Id);
        _lru.Remove(node);
        _bytes -= node.Value.Bytes;
        _diagnostics.ResidentBytes -= node.Value.Bytes;
        _diagnostics.ResidentResources--;
        if (eviction)
            _diagnostics.Evictions++;
        if (dispose)
            node.Value.Resource.Dispose();
    }

    /// <summary>Lost GL contexts abandon names without calling into a replacement context.</summary>
    public void Clear(bool disposeResources = true)
    {
        Check();
        Exception? failure = null;
        while (_lru.First is { } node)
        {
            try
            {
                Remove(node, disposeResources, false);
            }
            catch (Exception error)
            {
                failure ??= error;
            }
        }

        if (failure is not null)
            throw failure;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        Check();
        try
        {
            Clear();
        }
        finally
        {
            _disposed = true;
        }
    }
}
