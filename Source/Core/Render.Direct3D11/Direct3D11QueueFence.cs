using MicroSugar.Mxui.Rendering;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Direct3D11;
public sealed unsafe partial class Direct3D11Device
{
    /// <summary>Optional D3D11.4 hardware timeline; unsupported drivers throw. No CPU wait,
    /// cross-device handle export, or implicit background use of the immediate context.</summary>
    public IGpuQueueFence CreateQueueFence()
    {
        CheckDeviceStatus();
        if (IsDeferred) throw new NotSupportedException("Signal and wait on the immediate submission queue.");
        return new Direct3D11QueueFence(this);
    }
}

internal sealed unsafe class Direct3D11QueueFence : IGpuQueueFence
{
    private readonly Direct3D11Device _owner;
    private nint _context, _fence;
    private ulong _value;
    public GraphicsDeviceIdentity Identity { get; }

    internal Direct3D11QueueFence(Direct3D11Device owner)
    {
        _owner = owner;
        Identity = owner.Identity;
        nint device = 0, fence = 0;
        try
        {
            device = QI(owner.Device, new("8ffde202-a0e7-45df-9e01-e837801b5ea0"));
            _context = QI(owner.Context, new("917600da-f58c-4c33-98d8-3e15b390fa24"));
            var id = new Guid("affde9d1-1df7-4bb7-8a34-0f46251dab80");
            HR(((delegate* unmanaged[Stdcall]<nint, ulong, uint, Guid*, nint*, int> )Table(device)[68])(device, 0, 0, &id, &fence));
            _fence = fence;
            fence = 0;
        }
        catch
        {
            Release(ref _context);
            Release(ref _fence);
            throw;
        }
        finally
        {
            Release(ref fence);
            Release(ref device);
        }
    }

    private void Check()
    {
        _owner.CheckDeviceStatus();
        if (_fence == 0)
            throw new ObjectDisposedException(nameof(Direct3D11QueueFence));
        if (_owner.Identity.Generation != Identity.Generation)
            throw new InvalidOperationException("Stale fence generation.");
    }

    public GpuFencePoint Signal()
    {
        Check();
        var value = checked(_value + 1);
        if (value == ulong.MaxValue)
            throw new InvalidOperationException("Fence timeline exhausted.");
        HR(((delegate* unmanaged[Stdcall]<nint, nint, ulong, int> )Table(_context)[147])(_context, _fence, value));
        _value = value;
        return new(this, value);
    }

    public bool CanWait(GpuFencePoint point) => _fence != 0 && !_owner.IsDisposed && !_owner.IsDeviceLost && _owner.CheckAccess() && _owner.Identity.Generation == Identity.Generation && point?.Fence is Direct3D11QueueFence f && ReferenceEquals(f._owner, _owner) && f._fence != 0 && f.Identity.Generation == Identity.Generation && point.Value <= f._value;
    public void EnqueueWait(GpuFencePoint point)
    {
        Check();
        if (!CanWait(point))
            throw new NotSupportedException("Foreign, stale or unissued D3D11 fence.");
        var f = (Direct3D11QueueFence)point.Fence;
        HR(((delegate* unmanaged[Stdcall]<nint, nint, ulong, int> )Table(_context)[148])(_context, f._fence, point.Value));
    }

    public bool IsComplete(GpuFencePoint point)
    {
        Check();
        if (!ReferenceEquals(point?.Fence, this) || point.Value > _value)
            throw new ArgumentException("Not an issued token from this fence.", nameof(point));
        var completed = ((delegate* unmanaged[Stdcall]<nint, ulong> )Table(_fence)[8])(_fence);
        if (completed == ulong.MaxValue)
            throw new InvalidOperationException("D3D11 fence device removed.");
        return completed >= point.Value;
    }

    public void Dispose()
    {
        if (!_owner.CheckAccess())
            throw new InvalidOperationException("Release fence on its device thread.");
        Release(ref _fence);
        Release(ref _context);
    }
}
