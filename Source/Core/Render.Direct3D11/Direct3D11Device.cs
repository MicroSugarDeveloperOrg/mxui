using MicroSugar.Mxui.Rendering.Composition;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Direct3D11;

/// <summary>Explicitly created, hardware D3D11/BGRA device with one ordered immediate queue.
/// No Render3D reference, runtime shaders, timer, CPU readback or automatic software fallback.</summary>
public sealed unsafe partial class Direct3D11Device : IGraphicsDevice, IGraphicsAdapterIdentityFeature
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly HashSet<IGpuSurfaceLease> _surfaces = new();
    private readonly long _maximumBytes;
    private nint _device, _context;
    private long _generation = 1;
    private bool _disposed;
    private int _removedReason;
    private readonly Guid _deviceId = Guid.NewGuid(), _queueId = Guid.NewGuid();
    public GpuBackend GpuBackend => GpuBackend.Direct3D;
    public Guid DeviceId => _deviceId;
    public GraphicsDeviceIdentity Identity { get; private set; }
    public bool IsDisposed => _disposed;
    public bool IsDeviceLost => _removedReason < 0;
    public long AllocatedSurfaceBytes { get; private set; }
    public bool CheckAccess() => _thread == Environment.CurrentManagedThreadId;
    /// <summary>Calls use on the owning thread with borrowed device and context pointers. Neither pointer may escape the call.</summary>
    public void WithDevice(Action<nint, nint> use)
    {
        Check();
        use(_device, _context);
    }

    internal nint Device { get { Check(); return _device; } }
    internal nint Context { get { Check(); return _context; } }
    public Direct3D11Device(long maximumSurfaceBytes = 128L * 1024 * 1024)
        : this(null, maximumSurfaceBytes) { }

    /// <summary>Select a verified hardware DXGI LUID explicitly. No WARP fallback.</summary>
    public Direct3D11Device(GraphicsAdapterIdentity? adapterIdentity, long maximumSurfaceBytes = 128L * 1024 * 1024)
    {
        if (maximumSurfaceBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumSurfaceBytes));
        _maximumBytes = maximumSurfaceBytes;
        Identity = new(GpuBackend, _deviceId, _queueId, _generation);
        nint device = 0, context = 0, adapter = 0; uint level = 0;
        uint* levels = stackalloc uint[] { 0xb100, 0xb000, 0xa100, 0xa000 };
        try
        {
            if (adapterIdentity is not null) adapter = Direct3D11Adapters.Open(adapterIdentity);
            HR(D3D11CreateDevice(adapter, adapter == 0 ? 1u : 0u, 0, 0x20, levels, 4, 7, &device, &level, &context));
            _device = QI(device, new("a04bfb29-08ef-43d6-a49c-a9bdbdcbe686"));
            _context = QI(context, new("bb2c6faa-b5fb-4082-8e6b-388b8cfa90e1"));
        }
        catch { Release(ref _context); Release(ref _device); throw; }
        finally { Release(ref context); Release(ref device); Release(ref adapter); }
    }
    // WinUI borrows its actual Win2D device, never creates a lookalike on the same adapter.
    /// <summary>Obtains a disposable device wrapper from a live texture. The caller retains ownership of the texture.</summary>
    public static Direct3D11Device BorrowTextureDevice(nint texture)
    {
        if (texture == 0) throw new ArgumentException("A valid texture is required.", nameof(texture));
        return new Direct3D11Device(texture, true);
    }
    /// <summary>Retain the actual hardware D3D11 device and its immediate context for same-device
    /// interop. The caller keeps its original reference; this wrapper releases only its own references.</summary>
    public static Direct3D11Device BorrowNativeDevice(nint device)
    {
        if (device == 0) throw new ArgumentException("A valid D3D11 device is required.", nameof(device));
        return new Direct3D11Device(device, false);
    }
    private Direct3D11Device(nint texture, bool borrowed)
    {
        _maximumBytes = 128L * 1024 * 1024; Identity = new(GpuBackend, _deviceId, _queueId, _generation);
        nint device = 0, context = 0;
        try
        {
            if (borrowed) ((delegate* unmanaged[Stdcall]<nint, nint*, void>)Table(texture)[3])(texture, &device);
            else device = QI(texture, new("db6f6ddb-ac77-4e88-8253-819df9bbf140"));
            _device = QI(device, new("a04bfb29-08ef-43d6-a49c-a9bdbdcbe686"));
            ((delegate* unmanaged[Stdcall]<nint, nint*, void>)Table(device)[40])(device, &context);
            _context = QI(context, new("bb2c6faa-b5fb-4082-8e6b-388b8cfa90e1"));
        }
        catch { Release(ref _context); Release(ref _device); throw; }
        finally { Release(ref context); Release(ref device); }
    }
    public void Check()
    {
        if (!CheckAccess()) throw new InvalidOperationException("Use the owning graphics thread.");
        if (_disposed) throw new ObjectDisposedException(nameof(Direct3D11Device));
    }
    public void CheckDeviceStatus()
    {
        Check();
        if (_removedReason < 0) { HR(_removedReason); return; }
        var reason = ((delegate* unmanaged[Stdcall]<nint, int>)Table(_device)[39])(_device);
        if (reason < 0)
        {
            _removedReason = reason;
            // Immediately invalidate existing leases on detection, but permit active scopes
            // and owners to release their COM references without calling a lost queue.
            InvalidateSurfaces(); HR(reason);
        }
    }
    public bool CanImport(GpuSurfaceDescriptor descriptor) => !_disposed && !IsDeviceLost && CheckAccess() && Identity.Owns(descriptor) &&
        descriptor.Format == GpuPixelFormat.Bgra8 && descriptor.AlphaMode == GpuAlphaMode.Premultiplied &&
        descriptor.ColorSpace == GpuColorSpace.Srgb && descriptor.Origin == GpuSurfaceOrigin.TopLeft;
    public bool CanImportAdvancedColor(GpuSurfaceDescriptor descriptor) => !_disposed && !IsDeviceLost && CheckAccess() && Identity.Owns(descriptor) &&
        (descriptor.Format == GpuPixelFormat.Rgba16Float && descriptor.ColorSpace == GpuColorSpace.ExtendedLinearSrgb || descriptor.Format == GpuPixelFormat.Rgb10A2 && descriptor.ColorSpace == GpuColorSpace.Hdr10Pq) &&
        descriptor.AlphaMode == GpuAlphaMode.Premultiplied && descriptor.Origin == GpuSurfaceOrigin.TopLeft;
    public IGpuSurfaceLease CreateGpuSurface(int pixelWidth, int pixelHeight) => CreateGpuSurface(pixelWidth, pixelHeight, GpuPixelFormat.Bgra8, GpuColorSpace.Srgb);
    public IGpuSurfaceLease CreateGpuSurface(int pixelWidth, int pixelHeight, GpuPixelFormat format, GpuColorSpace colorSpace)
    {
        Check(); CheckDeviceStatus();
        var descriptor = new GpuSurfaceDescriptor(GpuBackend, DeviceId, _generation, pixelWidth, pixelHeight,
            format, GpuAlphaMode.Premultiplied, colorSpace, GpuSurfaceOrigin.TopLeft, 1, 1, _queueId);
        if (!CanImport(descriptor) && !CanImportAdvancedColor(descriptor)) throw new NotSupportedException("Unsupported GPU surface color/precision pair.");
        if (_surfaces.Count >= 64 || descriptor.EstimatedBytes > _maximumBytes - AllocatedSurfaceBytes)
            throw new InvalidOperationException("Graphics surface budget exceeded.");
        var desc = new TextureDesc { Width = (uint)pixelWidth, Height = (uint)pixelHeight, MipLevels = 1,
            ArraySize = 1, Format = format == GpuPixelFormat.Rgba16Float ? 10u : format == GpuPixelFormat.Rgb10A2 ? 24u : 87u, SampleCount = 1, BindFlags = 0x28 };
        nint texture = 0;
        HR(((delegate* unmanaged[Stdcall]<nint, TextureDesc*, void*, nint*, int>)Table(_device)[5])(_device, &desc, null, &texture));
        var resource = new Direct3D11Texture(this, texture, descriptor);
        GpuSurfaceLease<Direct3D11Texture>? lease = null;
        lease = new(descriptor, resource, value =>
        { try { value.Dispose(); } finally { _surfaces.Remove(lease!); AllocatedSurfaceBytes -= descriptor.EstimatedBytes; } },
            () => CanImport(descriptor) || CanImportAdvancedColor(descriptor), new OrderedGpuQueueSynchronization());
        _surfaces.Add(lease); AllocatedSurfaceBytes += descriptor.EstimatedBytes; return lease;
    }
    /// <summary>Invalidates old leases without pretending to recover a removed device.
    /// A removed device requires recreation by its application owner.</summary>
    public void InvalidateSurfaces()
    {
        Check(); _generation = checked(_generation + 1); Identity = new(GpuBackend, DeviceId, _queueId, _generation);
        foreach (var lease in _surfaces.ToArray()) lease.Dispose();
    }
    public void Dispose()
    {
        if (_disposed) return; Check(); _disposed = true;
        try { foreach (var lease in _surfaces.ToArray()) lease.Dispose(); }
        finally { Release(ref _context); Release(ref _device); }
    }
}

/// <summary>Native pointer remains private to the optional Windows adapters; a read/write lease
/// scope must remain active while accessing it. Disposal follows the lease's deferred release.</summary>
public sealed class Direct3D11Texture : IDisposable
{
    /// <summary>Checks exact device ownership without accessing native memory.</summary>
    public bool BelongsTo(Direct3D11Device device) => ReferenceEquals(device, Owner);

    /// <summary>Calls use synchronously on the device thread. Do not retain or release the borrowed texture pointer.</summary>
    public void WithTexture(Action<nint> use)
    {
        Owner.Check();
        ObjectDisposedException.ThrowIf(Native == 0, this);
        use(Native);
    }

    internal readonly Direct3D11Device Owner;
    internal nint Native;
    public GpuSurfaceDescriptor Descriptor { get; }
    internal Direct3D11Texture(Direct3D11Device owner, nint native, GpuSurfaceDescriptor descriptor)
    { Owner = owner; Native = native; Descriptor = descriptor; }
    public void Dispose() { if (!Owner.CheckAccess()) throw new InvalidOperationException("Release on the device thread."); Release(ref Native); }
}
