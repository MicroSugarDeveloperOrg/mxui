namespace MicroSugar.Mxui.Rendering.Composition;
/// <summary>One producer and one consumer submission domain on the same current device.
/// CPU scopes exclude concurrent overwrite; timeline waits additionally protect pending GPU work.
/// Borrowed fences and textures must outlive queued commands. This protocol is thread safe;
/// GpuSurfaceLease itself remains device-thread affine and is not a background texture mailbox.</summary>
public sealed class FencedGpuQueueSynchronization : IGpuFrameSynchronization
{
    private readonly object _gate = new();
    private readonly IGpuQueueFence _producer, _consumer;
    private GpuFencePoint? _written, _read;
    private bool _writing, _faulted;
    private int _readers;
    public FencedGpuQueueSynchronization(IGpuQueueFence producer, IGpuQueueFence consumer)
    {
        _producer = producer ?? throw new ArgumentNullException(nameof(producer));
        _consumer = consumer ?? throw new ArgumentNullException(nameof(consumer));
        var a = producer.Identity;
        var b = consumer.Identity;
        if (a.Backend != b.Backend || a.DeviceId != b.DeviceId || a.Generation != b.Generation)
            throw new NotSupportedException("Cross-device/generation sharing requires an explicit resource transport adapter.");
    }

    private void Check()
    {
        if (_faulted)
            throw new InvalidOperationException("GPU synchronization failed; recreate the handoff and its resources.");
    }

    private void Wait(IGpuQueueFence queue, GpuFencePoint? point)
    {
        if (point is null)
            return;
        if (!queue.CanWait(point))
            throw new NotSupportedException("The queue cannot wait on this native fence.");
        queue.EnqueueWait(point);
    }

    public bool TryBeginWrite()
    {
        lock (_gate)
        {
            Check();
            if (_writing || _readers != 0)
                return false;
            try
            {
                Wait(_producer, _read);
                _read = null;
                _written = null;
                _writing = true;
                return true;
            }
            catch
            {
                _faulted = true;
                throw;
            }
        }
    }

    public void EndWrite(bool published)
    {
        lock (_gate)
        {
            Check();
            if (!_writing)
                throw new InvalidOperationException("No active writer.");
            try
            {
                _written = published ? _producer.Signal() : null;
            }
            catch
            {
                _faulted = true;
                throw;
            }
            finally
            {
                _writing = false;
            }
        }
    }

    public bool TryBeginRead(long frameVersion)
    {
        lock (_gate)
        {
            Check();
            if (_writing || _written is null || frameVersion <= 0)
                return false;
            try
            {
                Wait(_consumer, _written);
                _readers++;
                return true;
            }
            catch
            {
                _faulted = true;
                throw;
            }
        }
    }

    public void EndRead()
    {
        lock (_gate)
        {
            if (_readers == 0)
                throw new InvalidOperationException("No active reader.");
            try
            {
                Check();
                _read = _consumer.Signal();
            }
            catch
            {
                _faulted = true;
                throw;
            }
            finally
            {
                _readers--;
            }
        }
    }
}
