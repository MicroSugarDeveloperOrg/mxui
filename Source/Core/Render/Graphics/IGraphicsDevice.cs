using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional graphics device shared by 2D and texture producers. This contract has no
/// camera, mesh, shader compiler or Render3D dependency. The application owns the device;
/// attached hosts borrow it. Access and destruction use its owning thread.</summary>
public interface IGraphicsDevice : IRenderSurfaceGpuFeature, IDisposable
{
    GraphicsDeviceIdentity Identity { get; }
    bool IsDisposed { get; }
    bool CheckAccess();
    long AllocatedSurfaceBytes { get; }
    bool CanImport(GpuSurfaceDescriptor descriptor);
}

/// <summary>Advertised only by hosts explicitly using a shared device. Missing means unsupported,
/// not a request to initialize GPU/3D or to copy software pixels into a texture.</summary>
public interface IRenderSurfaceGraphicsDeviceFeature : IRenderSurfaceFeature
{
    IGraphicsDevice GraphicsDevice { get; }
}

/// <summary>Device, queue and generation must all agree; physical adapter equality is insufficient.
/// Queue identity denotes an ordered submission domain, not an implicit cross-queue fence.</summary>
public sealed class GraphicsDeviceIdentity
{
    public GpuBackend Backend { get; }
    public Guid DeviceId { get; }
    public Guid QueueId { get; }
    public long Generation { get; }
    public GraphicsDeviceIdentity(GpuBackend backend, Guid deviceId, Guid queueId, long generation)
    {
        if (!Enum.IsDefined(typeof(GpuBackend), backend)) throw new ArgumentOutOfRangeException(nameof(backend));
        if (deviceId == Guid.Empty) throw new ArgumentException("A device identity is required.", nameof(deviceId));
        if (queueId == Guid.Empty) throw new ArgumentException("An ordered queue identity is required.", nameof(queueId));
        if (generation < 0) throw new ArgumentOutOfRangeException(nameof(generation));
        Backend = backend; DeviceId = deviceId; QueueId = queueId; Generation = generation;
    }
    public bool Owns(GpuSurfaceDescriptor descriptor) => descriptor is not null &&
        descriptor.Backend == Backend && descriptor.DeviceId == DeviceId &&
        descriptor.QueueId == QueueId && descriptor.Generation == Generation;
}
