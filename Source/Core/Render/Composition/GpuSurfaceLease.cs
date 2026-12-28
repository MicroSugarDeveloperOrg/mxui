namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Nonblocking GPU ownership protocol. A backend must account for queue ordering/fences:
/// EndRead releases CPU ownership but must not allow an unordered GPU writer to overwrite pending reads.</summary>
public interface IGpuFrameSynchronization
{
    bool TryBeginWrite();
    void EndWrite(bool published);
    bool TryBeginRead(long frameVersion);
    void EndRead();
}

/// <summary>For one ordered GPU queue and one UI thread only. Not a cross-device or cross-thread fence.</summary>
public sealed class OrderedGpuQueueSynchronization : IGpuFrameSynchronization
{
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private bool _writing;
    private int _readers;
    private void Check() { if (_threadId != Environment.CurrentManagedThreadId) throw new InvalidOperationException("GPU queue belongs to its UI thread."); }
    public bool TryBeginWrite() { Check(); if (_writing || _readers != 0) return false; _writing = true; return true; }
    public void EndWrite(bool published) { Check(); if (!_writing) throw new InvalidOperationException("No active GPU writer."); _writing = false; }
    public bool TryBeginRead(long frameVersion) { Check(); if (_writing || frameVersion <= 0) return false; _readers++; return true; }
    public void EndRead() { Check(); if (_readers == 0) throw new InvalidOperationException("No active GPU reader."); _readers--; }
}

public interface IGpuSurfaceLease : IDisposable
{
    GpuSurfaceDescriptor Descriptor { get; }
    bool IsValid { get; }
    long FrameVersion { get; }
    bool TryBeginWrite(out GpuSurfaceWriteFrame? frame);
    bool TryAcquireRead(out GpuSurfaceReadFrame? frame);
}

internal interface IGpuReaderNotifications
{
    event EventHandler? ReadersDrained;
    Action<Action>? DispatchReadEnd { set; }
}

/// <summary>Device resource lease. Dispose invalidates immediately, but native release waits for active
/// scopes. All methods and release callbacks run on the owning device/UI thread.</summary>
public sealed class GpuSurfaceLease<TResource> : IGpuSurfaceLease, IGpuReaderNotifications where TResource : class
{
    private Action<Action>? _dispatchReadEnd;
    Action<Action>? IGpuReaderNotifications.DispatchReadEnd { set => _dispatchReadEnd = value; }
    private event EventHandler? ReadersDrained;
    event EventHandler? IGpuReaderNotifications.ReadersDrained
    {
        add => ReadersDrained += value;
        remove => ReadersDrained -= value;
    }

    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly TResource _resource;
    private readonly Action<TResource> _release;
    private readonly Func<bool> _generationIsCurrent;
    private readonly IGpuFrameSynchronization _synchronization;
    private bool _disposed, _released, _writing;
    private int _readers;
    private long _lastPublishedVersion;
    public GpuSurfaceDescriptor Descriptor { get; }
    public long FrameVersion { get; private set; }
    public bool IsValid { get { Check(); return !_disposed && _generationIsCurrent(); } }
    public GpuSurfaceLease(GpuSurfaceDescriptor descriptor, TResource resource, Action<TResource> release,
        Func<bool> generationIsCurrent, IGpuFrameSynchronization synchronization)
    {
        Descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
        _resource = resource ?? throw new ArgumentNullException(nameof(resource));
        _release = release ?? throw new ArgumentNullException(nameof(release));
        _generationIsCurrent = generationIsCurrent ?? throw new ArgumentNullException(nameof(generationIsCurrent));
        _synchronization = synchronization ?? throw new ArgumentNullException(nameof(synchronization));
    }
    private void Check() { if (_threadId != Environment.CurrentManagedThreadId) throw new InvalidOperationException("GPU resource belongs to its device thread."); }
    public bool TryBeginWrite(out GpuSurfaceWriteFrame? frame)
    {
        Check(); frame = null;
        if (!IsValid || _writing || _readers != 0 || !_synchronization.TryBeginWrite()) return false;
        _writing = true;
        frame = new(_resource, () => IsValid, published =>
        {
            Check();
            try
            {
                FrameVersion = 0; // A failed native signal must not expose overwritten pixels.
                _synchronization.EndWrite(published && IsValid);
                // An aborted writer may already have overwritten the single texture. Never reuse
                // its old published version as if those pixels were still intact.
                if (published && IsValid) FrameVersion = _lastPublishedVersion = checked(_lastPublishedVersion + 1);
            }
            finally { _writing = false; ReleaseIfIdle(); }
        });
        return true;
    }
    public bool TryAcquireRead(out GpuSurfaceReadFrame? frame)
    {
        Check(); frame = null;
        if (!IsValid || _writing || FrameVersion == 0 || !_synchronization.TryBeginRead(FrameVersion)) return false;
        _readers++;
        frame = new(_resource, Descriptor, FrameVersion, () => IsValid, () =>
        {
            Check();
            try { _synchronization.EndRead(); }
            finally { _readers--; ReleaseIfIdle(); }
            if (_readers == 0 && !_disposed) ReadersDrained?.Invoke(this, EventArgs.Empty);
        }, _dispatchReadEnd);
        return true;
    }
    public void Dispose() { Check(); if (_disposed) return; _disposed = true; ReleaseIfIdle(); }
    private void ReleaseIfIdle()
    { if (!_disposed || _released || _writing || _readers != 0) return; _released = true; _release(_resource); }
}

public sealed class GpuSurfaceWriteFrame : IDisposable
{
    private readonly object _resource;
    private readonly Func<bool> _valid;
    private Action<bool>? _end;
    private bool _published;
    internal GpuSurfaceWriteFrame(object resource, Func<bool> valid, Action<bool> end) { _resource = resource; _valid = valid; _end = end; }
    public TResource GetResource<TResource>() where TResource : class
    {
        if (_end is null || !_valid()) throw new ObjectDisposedException(nameof(GpuSurfaceWriteFrame));
        return _resource as TResource ?? throw new NotSupportedException("GPU resource type is not supported by this backend.");
    }
    /// <summary>Call only after closing/submitting the producer's native drawing commands.</summary>
    public void Publish() { if (_end is null || !_valid()) throw new ObjectDisposedException(nameof(GpuSurfaceWriteFrame)); _published = true; }
    public void Dispose() { var end = _end; if (end is null) return; _ = _valid(); _end = null; end(_published); }
}

public sealed class GpuSurfaceReadFrame : IDisposable
{
    private readonly object _resource;
    private readonly Func<bool> _valid;
    private Action? _end;
    public GpuSurfaceDescriptor Descriptor { get; }
    public long FrameVersion { get; }
    private readonly int _owner = Environment.CurrentManagedThreadId;
    private readonly Action<Action>? _dispatchReadEnd;
    internal GpuSurfaceReadFrame(object resource, GpuSurfaceDescriptor descriptor, long version, Func<bool> valid,
        Action end, Action<Action>? dispatchReadEnd = null)
    {
        _resource = resource; Descriptor = descriptor; FrameVersion = version; _valid = valid; _end = end;
        // A read can outlive its slot. Capture the return path while still attached.
        _dispatchReadEnd = dispatchReadEnd;
    }
    public TResource GetResource<TResource>() where TResource : class
    {
        if (Volatile.Read(ref _end) is null || !_valid()) throw new ObjectDisposedException(nameof(GpuSurfaceReadFrame));
        return _resource as TResource ?? throw new NotSupportedException("GPU resource type is not supported by this backend.");
    }
    public void Dispose()
    {
        if (Volatile.Read(ref _end) is null) return;
        if (_owner != Environment.CurrentManagedThreadId)
        {
            // Only opted-in producers can return a read from a worker. Generation
            // checks, queue synchronization and native disposal remain owner-only.
            if (_dispatchReadEnd is null)
                throw new InvalidOperationException("GPU resource belongs to its device thread.");
            if (Interlocked.Exchange(ref _end, null) is { } end) _dispatchReadEnd(end);
            return;
        }
        Interlocked.Exchange(ref _end, null)?.Invoke();
    }
}
