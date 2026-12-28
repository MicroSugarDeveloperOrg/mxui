using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Direct3D11;
public sealed unsafe partial class Direct3D11Device
{
    /// <summary>Reports whether commands are recorded for deferred execution.</summary>
    public bool IsDeferred { get; }

    // Called on the worker. Retained native device is transferred by the caller; this
    // adapter never obtains or calls the UI's immediate context on the worker thread.
    internal static Direct3D11Device CreateDeferred(nint retainedDevice, GraphicsDeviceIdentity identity) => new(retainedDevice, identity);
    private Direct3D11Device(nint retainedDevice, GraphicsDeviceIdentity identity)
    {
        _maximumBytes = 0;
        _device = retainedDevice;
        IsDeferred = true;
        _deviceId = identity.DeviceId;
        _generation = identity.Generation;
        Identity = new(GpuBackend, _deviceId, _queueId, _generation);
        nint context = 0;
        try
        {
            HR(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int> )Table(_device)[44])(_device, 0, &context));
            _context = context;
        }
        catch
        {
            Release(ref _device);
            throw;
        }
    }

    internal nint RetainNativeDevice()
    {
        CheckDeviceStatus();
        ((delegate* unmanaged[Stdcall]<nint, uint> )Table(_device)[1])(_device);
        return _device;
    }

    internal nint FinishRecording()
    {
        Check();
        if (!IsDeferred)
            throw new InvalidOperationException("Not a recording context.");
        nint commands = 0;
        HR(((delegate* unmanaged[Stdcall]<nint, int, nint*, int> )Table(_context)[114])(_context, 0, &commands));
        return commands;
    }

    internal void ExecuteRecording(nint commands, GraphicsDeviceIdentity identity)
    {
        CheckDeviceStatus();
        if (IsDeferred || identity.DeviceId != DeviceId || identity.Generation != Identity.Generation)
            throw new NotSupportedException("Foreign or stale recording.");
        ((delegate* unmanaged[Stdcall]<nint, nint, int, void> )Table(_context)[58])(_context, commands, 1);
        CheckDeviceStatus();
    }
}
