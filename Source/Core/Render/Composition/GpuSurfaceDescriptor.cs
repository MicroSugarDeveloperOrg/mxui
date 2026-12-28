namespace MicroSugar.Mxui.Rendering.Composition;

public enum GpuBackend { Direct3D, Metal, Vulkan, OpenGL, WebGpu }
public enum GpuPixelFormat { Rgba8, Bgra8, Rgba16Float, Rgb10A2 }
public enum GpuAlphaMode { Premultiplied, Straight, Opaque }
public enum GpuColorSpace { Srgb, LinearSrgb, ExtendedLinearSrgb, Hdr10Pq, ExtendedDisplayP3 }
public enum GpuSurfaceOrigin { TopLeft, BottomLeft }

/// <summary>Device and generation are part of identity. No raw pointers cross the shared UI API.</summary>
public sealed class GpuSurfaceDescriptor
{
    public GpuBackend Backend { get; }
    public Guid DeviceId { get; }
    public Guid QueueId { get; }
    /// <summary>Resource generation validated by its graphics importer. It need not equal
    /// a window/presentation generation: many hosts may borrow one unchanged device.</summary>
    public long Generation { get; }
    public int PixelWidth { get; }
    public int PixelHeight { get; }
    public GpuPixelFormat Format { get; }
    public GpuAlphaMode AlphaMode { get; }
    public GpuColorSpace ColorSpace { get; }
    public GpuSurfaceOrigin Origin { get; }
    public double ScaleX { get; }
    public double ScaleY { get; }
    public long EstimatedBytes { get; }
    public GpuSurfaceDescriptor(GpuBackend backend, Guid deviceId, long generation, int pixelWidth, int pixelHeight,
        GpuPixelFormat format = GpuPixelFormat.Bgra8, GpuAlphaMode alphaMode = GpuAlphaMode.Premultiplied,
        GpuColorSpace colorSpace = GpuColorSpace.Srgb, GpuSurfaceOrigin origin = GpuSurfaceOrigin.TopLeft,
        double scaleX = 1, double scaleY = 1)
        : this(backend, deviceId, generation, pixelWidth, pixelHeight, format, alphaMode, colorSpace, origin, scaleX, scaleY, deviceId) { }

    public GpuSurfaceDescriptor(GpuBackend backend, Guid deviceId, long generation, int pixelWidth, int pixelHeight,
        GpuPixelFormat format, GpuAlphaMode alphaMode, GpuColorSpace colorSpace, GpuSurfaceOrigin origin,
        double scaleX, double scaleY, Guid queueId)
    {
        if (deviceId == Guid.Empty || generation < 0 || pixelWidth <= 0 || pixelHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(pixelWidth));
        if (queueId == Guid.Empty) throw new ArgumentException("An ordered queue identity is required.", nameof(queueId));
        if (colorSpace is GpuColorSpace.ExtendedLinearSrgb or GpuColorSpace.ExtendedDisplayP3 && format != GpuPixelFormat.Rgba16Float || colorSpace == GpuColorSpace.Hdr10Pq && format != GpuPixelFormat.Rgb10A2)
            throw new ArgumentException("HDR requires its explicit high-precision pixel format.", nameof(format));
        CompositionVisual.Finite(scaleX); CompositionVisual.Finite(scaleY);
        if (scaleX <= 0 || scaleY <= 0 || !Enum.IsDefined(typeof(GpuBackend), backend) ||
            !Enum.IsDefined(typeof(GpuPixelFormat), format) || !Enum.IsDefined(typeof(GpuAlphaMode), alphaMode) ||
            !Enum.IsDefined(typeof(GpuColorSpace), colorSpace) || !Enum.IsDefined(typeof(GpuSurfaceOrigin), origin))
            throw new ArgumentOutOfRangeException(nameof(format));
        Backend = backend; DeviceId = deviceId; Generation = generation; PixelWidth = pixelWidth; PixelHeight = pixelHeight;
        // The legacy constructor forwards DeviceId as its single-queue identity.
        QueueId = queueId;
        Format = format; AlphaMode = alphaMode; ColorSpace = colorSpace; Origin = origin; ScaleX = scaleX; ScaleY = scaleY;
        EstimatedBytes = checked((long)pixelWidth * pixelHeight * (format == GpuPixelFormat.Rgba16Float ? 8 : 4));
    }
}
