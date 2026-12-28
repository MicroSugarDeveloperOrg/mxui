namespace MicroSugar.Mxui.Rendering;
/// <summary>Optional real GPU timeline. Signal follows all submitted work; EnqueueWait inserts
/// a GPU-side dependency without blocking the CPU. The owner must first submit pending encoders.
/// Implementations enforce their queue's thread rules. Never implies cross-device texture sharing.</summary>
public interface IGpuQueueFence : IDisposable
{
    GraphicsDeviceIdentity Identity { get; }

    GpuFencePoint Signal();
    bool CanWait(GpuFencePoint point);
    void EnqueueWait(GpuFencePoint point);
    bool IsComplete(GpuFencePoint point);
}

/// <summary>Immutable token; the fence owner must outlive every queued use. No raw native handle.</summary>
public sealed class GpuFencePoint
{
    public IGpuQueueFence Fence { get; }
    public ulong Value { get; }

    public GpuFencePoint(IGpuQueueFence fence, ulong value)
    {
        Fence = fence ?? throw new ArgumentNullException(nameof(fence));
        if (value == 0 || value == ulong.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value));
        Value = value;
    }
}
