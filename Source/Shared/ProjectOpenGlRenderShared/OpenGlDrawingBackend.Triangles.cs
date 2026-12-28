using System.Numerics;
using MicroSugar.Mxui.Rendering.Composition;

#if MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif
public sealed unsafe partial class OpenGlDrawingBackend : IGpuScene3DSurfaceFeature, IGpuMeshDiagnosticsFeature, IGpuBackgroundScene3DSurfaceFeature, IGlSurfaceTargetFeature, IAdvancedColorGpuSurfaceFeature
#if MXUI_GLES
    , IGpuTriangleSurfaceLimitsFeature
#endif
{
#if MXUI_GLES
    int IGpuTriangleSurfaceLimitsFeature.MaximumTrianglePixelDimension => _maximumTextureSize;
    long IGpuTriangleSurfaceLimitsFeature.MaximumTrianglePoolBytes
    {
        get
        {
            // The 3D pool shares the texture budget with the root, cached
            // composition layers and glyph uploads on this context.
            var rootBytes = Root?.Texture.Bytes ?? 0;
            var glyphHeadroom = OpenGlDrawingSession.GlyphTileSize * OpenGlDrawingSession.GlyphTileSize * 4L;
            return Math.Max(0, MaximumTextureBytes - Math.Max(TextureBytes, rootBytes * 2) - glyphHeadroom);
        }
    }
#endif
    bool IGlSurfaceTargetFeature.IsOpenGles => Gl.IsEs;
    nint IGlSurfaceTargetFeature.GetProcAddress(string name) => Gl.Resolve(name);
    void IGlSurfaceTargetFeature.WithTarget(GpuSurfaceWriteFrame target, Action<int, int> draw) => WithGpuSurfaceTarget(target, draw);
    IDisposable IGlSurfaceTargetFeature.OwnResources(Action release, Action abandon) => OwnGpuInterop(release, abandon);
    private GlTriangleDevice? _triangleDevice;
    internal GlTriangleDevice Triangles => _triangleDevice ??= new(Gl, MaximumTextureBytes, () => TextureBytes);
    public event EventHandler? BackgroundCapacityAvailable { add { Triangles.BackgroundCapacityAvailable+=value; } remove { if(_triangleDevice is not null)_triangleDevice.BackgroundCapacityAvailable-=value; } }
    public Exception? BackgroundRenderError => _triangleDevice?.BackgroundRenderError;
    public bool TryRecordTriangles(GpuSurfaceWriteFrame frame,IReadOnlyList<GpuTriangleBatch> batches,Matrix4x4 matrix,bool transparent,out Task<IGpuTriangleSubmission>? completion)
    {
        Check();Active?.Flush();
        return Triangles.TryRecordTriangles(frame,batches,matrix,transparent,out completion);
    }
    public bool TryRecordScene(GpuSurfaceWriteFrame frame, GpuScene3DSubmission submission, bool transparent, out Task<IGpuTriangleSubmission>? completion)
    {
        Check(); Active?.Flush();
        return Triangles.TryRecordScene(frame, submission, transparent, out completion);
    }
    public GpuBackend GpuBackend => GpuBackend.OpenGL;
    public Guid DeviceId => Triangles.DeviceId;
    public GpuMeshUploadDiagnostics MeshDiagnostics => Triangles.MeshDiagnostics;
    public string TriangleBackend => BackendName + " / indexed basic mesh + industrial scene3D";
    public GpuScene3DCapabilities SceneCapabilities => Triangles.SceneCapabilities;

    public bool CanImport(GpuSurfaceDescriptor descriptor) => !_disposed && _triangleDevice is not null && _triangleDevice.CanImport(descriptor);
    public IGpuSurfaceLease CreateGpuSurface(int width, int height)
    {
        Check();
        Active?.Flush();
        return Triangles.CreateGpuSurface(width, height);
    }

    public IGpuSurfaceLease CreateGpuSurface(int width, int height, GpuPixelFormat format, GpuColorSpace colorSpace)
    {
        Check(); Active?.Flush();
        if (!Hdr && colorSpace != GpuColorSpace.Srgb) throw new NotSupportedException("An SDR GL renderer cannot allocate HDR video targets.");
        return Triangles.CreateGpuSurface(width, height, format, colorSpace);
    }

    public void RenderTriangles(GpuSurfaceWriteFrame frame, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent)
    {
        Check();
        Active?.Flush();
        Triangles.RenderTriangles(frame, batches, viewProjection, transparent);
    }

    public void RenderScene(GpuSurfaceWriteFrame frame, GpuScene3DSubmission submission, bool transparent)
    {
        Check();
        Active?.Flush();
        Triangles.RenderScene(frame, submission, transparent);
    }

    private readonly GlInteropLifetimes _interop = new();
    internal IDisposable OwnGpuInterop(Action release, Action abandon)
    { Check(); return _interop.Own(release, abandon); }
    internal void WithGpuSurfaceTarget(GpuSurfaceWriteFrame frame, Action<int, int> draw)
    { Check(); Active?.Flush(); DrainTriangleTargets(); Triangles.WithTarget(frame, draw); }
    private void DrainTriangleTargets()
    { _triangleDevice?.DrainTriangleTargets(); _interop.Drain(); }
    private void ReleaseTriangles(bool abandoned) => DrawingSessionCleanup.Run(
        () => _interop.Release(abandoned),
        () => { if (abandoned) _triangleDevice?.Abandon(); else _triangleDevice?.Dispose(); });

    private long _triangleDepthBytes => _triangleDevice?.Bytes ?? 0;
}

internal sealed unsafe partial class OpenGlDrawingSession : IGpuSurfaceDrawingContext
{
    public bool DrawGpuSurface(IGpuSurfaceLease lease, Rect destination)
    {
        Check();
        ArgumentNullException.ThrowIfNull(lease);
        if (lease.Descriptor.ColorSpace == GpuColorSpace.ExtendedLinearSrgb && !_device.Hdr) throw new NotSupportedException("HDR cannot be sampled into an SDR GL session.");
        if (!_device.CanImport(lease.Descriptor) || !lease.TryAcquireRead(out var read))
            return false;
        using (read)
        {
            var target = read!.GetResource<GlTriangleDevice.TriangleTarget>();
            if (target.Owner != _device.Triangles || target.Retired)
                return false;
            // Submit the sampling draw before releasing CPU read ownership on this same ordered queue.
            Flush();
            Quad(destination, new MicroSugar.Mxui.Media.Color(255, 255, 255, 255), lease.Descriptor.ColorSpace == GpuColorSpace.Srgb ? 7 : 6, texture: new OpenGlDrawingBackend.Texture(target.Target.Texture.Handle, target.Target.Texture.Width, target.Target.Texture.Height), flipY: true);
            Flush();
            return true;
        }
    }
}
