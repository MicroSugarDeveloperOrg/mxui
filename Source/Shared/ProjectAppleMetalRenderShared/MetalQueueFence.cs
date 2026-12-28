using Metal;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering.Metal;
/// <summary>Optional same-device Metal shared-event timeline. Submit pending encoders before
/// Signal/EnqueueWait. Device, queue and current-generation callback are borrowed; owner must
/// retain them until queued work finishes. This adapter does not export cross-device resources.</summary>
public sealed class MetalQueueFence : IGpuQueueFence
{
    private readonly object _gate = new();
    private readonly IMTLCommandQueue _queue;
    private readonly IMTLSharedEvent _event;
    private readonly Func<bool> _isCurrent;
    private readonly nint _deviceHandle;
    private ulong _value;
    private bool _disposed;
    public GraphicsDeviceIdentity Identity { get; }

    public MetalQueueFence(IMTLDevice device, IMTLCommandQueue queue, GraphicsDeviceIdentity identity, Func<bool> isCurrent)
    {
        if (device is null || queue is null)
            throw new ArgumentNullException(nameof(device));
        Identity = identity ?? throw new ArgumentNullException(nameof(identity));
        _isCurrent = isCurrent ?? throw new ArgumentNullException(nameof(isCurrent));
        if (identity.Backend != GpuBackend.Metal || queue.Device.Handle != device.Handle)
            throw new ArgumentException("Use the queue's actual Metal device.");
        _queue = queue;
        _deviceHandle = device.Handle;
        _event = device.CreateSharedEvent() ?? throw new NotSupportedException("Metal shared events are unavailable.");
    }

    private void Check()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_isCurrent())
            throw new InvalidOperationException("Stale Metal fence generation.");
    }

    public GpuFencePoint Signal()
    {
        lock (_gate)
        {
            Check();
            var value = checked(_value + 1);
            if (value == ulong.MaxValue)
                throw new InvalidOperationException("Fence exhausted.");
            using var command = _queue.CommandBuffer() ?? throw new InvalidOperationException("Metal command buffer unavailable.");
            command.EncodeSignal(_event, value);
            command.Commit();
            _value = value;
            return new(this, value);
        }
    }

    // Native drawing frames may still be uncommitted. Put dependencies in that
    // actual command buffer; a separate earlier commit cannot cover pending sampling.
    internal GpuFencePoint SignalInCommand(IMTLCommandBuffer command)
    {
        lock(_gate)
        {
            Check(); if(command.CommandQueue.Handle!=_queue.Handle)throw new NotSupportedException("Foreign command queue.");
            var value=checked(_value+1);if(value==ulong.MaxValue)throw new InvalidOperationException("Fence exhausted.");
            command.EncodeSignal(_event,value);_value=value;return new(this,value);
        }
    }
    internal void WaitInCommand(GpuFencePoint point,IMTLCommandBuffer command)
    {
        Check();if(!CanWait(point)||command.CommandQueue.Handle!=_queue.Handle)throw new NotSupportedException("Foreign or stale queue dependency.");
        command.EncodeWait(((MetalQueueFence)point.Fence)._event,point.Value);
    }

    public bool CanWait(GpuFencePoint point)
    {
        lock (_gate)
        {
            if (_disposed || !_isCurrent())
                return false;
        }

        return point?.Fence is MetalQueueFence f && f.Accepts(point.Value, _deviceHandle, Identity);
    }

    private bool Accepts(ulong value, nint device, GraphicsDeviceIdentity identity)
    {
        lock (_gate)
        {
            return !_disposed && _isCurrent() && _deviceHandle == device && Identity.DeviceId == identity.DeviceId && Identity.Generation == identity.Generation && value <= _value;
        }
    }

    public void EnqueueWait(GpuFencePoint point)
    {
        // Acquire source independently: opposite-direction queue handoffs must never hold two gates.
        Check();
        if (!CanWait(point))
            throw new NotSupportedException("Foreign, stale or unissued Metal event.");
        var source = (MetalQueueFence)point.Fence;
        lock (_gate)
        {
            Check();
            using var command = _queue.CommandBuffer() ?? throw new InvalidOperationException("Metal command buffer unavailable.");
            command.EncodeWait(source._event, point.Value);
            command.Commit();
        }
    }

    public bool IsComplete(GpuFencePoint point)
    {
        lock (_gate)
        {
            Check();
            if (!ReferenceEquals(point?.Fence, this) || point.Value > _value)
                throw new ArgumentException("Not this fence's issued token.");
            return _event.SignaledValue >= point.Value;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;
            _disposed = true;
            _event.Dispose();
        }
    }
}
