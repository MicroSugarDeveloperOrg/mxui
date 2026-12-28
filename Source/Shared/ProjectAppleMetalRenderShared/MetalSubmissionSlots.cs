namespace MicroSugar.Mxui.Rendering.Metal;

// CPU ownership of a bounded number of asynchronous submissions. A distinct
// lease prevents delayed/double completion from releasing a newer use of a slot.
internal sealed class MetalSubmissionSlots(int count, Action redraw) : IDisposable
{
    private readonly object _gate = new();
    private readonly Lease?[] _slots = count > 0 ? new Lease?[count] : throw new ArgumentOutOfRangeException(nameof(count));
    private bool _retry, _disposed;
    internal sealed class Lease(MetalSubmissionSlots owner, int index) : IDisposable
    {
        internal readonly int Index = index;
        private int _completed;
        internal bool IsCompleted => Volatile.Read(ref _completed) != 0;
        public void Dispose() { if (Interlocked.Exchange(ref _completed, 1) == 0) owner.Complete(this); }
    }
    internal Lease? TryAcquire()
    {
        lock (_gate)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(MetalSubmissionSlots));
            for (var i = 0; i < _slots.Length; i++) if (_slots[i] is null) return _slots[i] = new(this, i);
            _retry = true; return null;
        }
    }
    private void Complete(Lease lease)
    {
        bool wake;
        lock (_gate)
        {
            if (_disposed || !ReferenceEquals(_slots[lease.Index], lease)) return;
            _slots[lease.Index] = null; wake = _retry; _retry = false;
        }
        if (wake) redraw();
    }
    public void Dispose() { lock (_gate) { _disposed = true; _retry = false; Array.Clear(_slots, 0, _slots.Length); } }
}
