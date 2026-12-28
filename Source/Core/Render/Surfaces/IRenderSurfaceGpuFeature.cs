using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional engine-independent GPU allocation. Returned leases are caller-owned and
/// invalidated on generation/device changes. Absence means unsupported, not an implicit CPU texture.</summary>
public interface IRenderSurfaceGpuFeature : IRenderSurfaceFeature
{
    GpuBackend GpuBackend { get; }
    Guid DeviceId { get; }
    IGpuSurfaceLease CreateGpuSurface(int pixelWidth, int pixelHeight);
}

/// <summary>Explicit high precision allocation. The caller must also verify the drawing
/// session's working space; allocation alone does not imply an HDR display.</summary>
public interface IAdvancedColorGpuSurfaceFeature : IRenderSurfaceGpuFeature
{
    GpuColorSpace WorkingColorSpace { get; }
    IGpuSurfaceLease CreateGpuSurface(int pixelWidth, int pixelHeight, GpuPixelFormat format, GpuColorSpace colorSpace);
}

/// <summary>Optional same-device texture import into a current drawing session.</summary>
public interface ICompositionSurfaceInteropFeature : IRenderSurfaceFeature
{
    bool CanImport(GpuSurfaceDescriptor descriptor);
}

/// <summary>Optional native GPU-only surface presentation. Does not imply a general 2D drawing
/// context or DrawingScene texture import. The producer and presenter must use the same device/queue.
/// False preserves the previous displayed frame; never wait synchronously for a fence.</summary>
public interface IGpuSurfacePresentationFeature : ICompositionSurfaceInteropFeature
{
    bool TryPresent(IGpuSurfaceLease surface, Rect destination);
}

public interface IGpuSurfaceDrawingContext : IDrawingContext
{
    /// <summary>False if no producer frame is ready. Must never synchronously block the UI for a fence.</summary>
    bool DrawGpuSurface(IGpuSurfaceLease surface, Rect destination);
}
