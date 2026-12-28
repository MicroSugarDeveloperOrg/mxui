namespace MicroSugar.Mxui.Rendering.Metal;

// Owner-thread registry. A session may detach while its native frame still has
// unsubmitted GPU references. Only the host, after publication/discard, drains it.
internal sealed class MetalInteropLifetimes : IDisposable
{
    private readonly HashSet<Lease> _leases = new();
    private bool _disposed;
    internal IDisposable Own(Action release)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(release);
        var lease = new Lease(release); _leases.Add(lease); return lease;
    }
    internal void Drain()
    {
        Exception? failure = null;
        foreach (var lease in _leases.Where(l => l.Retired).ToArray())
        {
            _leases.Remove(lease);
            try { lease.Release(); } catch (Exception error) { failure ??= error; }
        }
        if (failure is not null) throw failure;
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var lease in _leases) lease.Dispose();
        Drain();
    }
    private sealed class Lease(Action release) : IDisposable
    {
        private Action? _release = release;
        internal bool Retired { get; private set; }
        public void Dispose() => Retired = true;
        internal void Release() { var action = _release; _release = null; action?.Invoke(); }
    }
}
