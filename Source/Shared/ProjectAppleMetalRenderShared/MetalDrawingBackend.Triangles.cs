using System.Numerics;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering.Metal;
internal sealed unsafe partial class MetalDrawingBackend : IGpuScene3DSurfaceFeature, IGpuMeshDiagnosticsFeature, IGpuBackgroundScene3DSurfaceFeature, IGpuTriangleSurfaceLimitsFeature, IGpuTransientDepthFeature
{
    public bool UsesMemorylessDepth => Triangles.UsesMemorylessDepth;
    public long SingleTargetBudgetBytes => Triangles.SingleTargetBudgetBytes;
    private MetalTriangleDevice? _triangleDevice;
    private MetalTriangleDevice Triangles => _triangleDevice ??= new(Device, Queue, MaximumTextureBytes, () => TextureBytes,
        () => Frame?.PrepareExternalEncoding(), () => Active?.Flush(), observer => Frame!.ObserveSubmission(observer));
    public GpuBackend GpuBackend => GpuBackend.Metal;
    public int MaximumTrianglePixelDimension => 4096;
    public long MaximumTrianglePoolBytes
    {
        get
        {
            // Keep room for the root and one full-size composition layer even
            // if the layer is painted after the viewport. Either frame slot
            // can still retain a full glyph tile while the other uploads it.
            var rootBytes = Root?.Texture.Bytes ?? 0;
            var glyphHeadroom = MetalDrawingSession.GlyphTileSize * MetalDrawingSession.GlyphTileSize * 4L * Buffers.Length;
            return Math.Max(0, MaximumTextureBytes - Math.Max(TextureBytes, rootBytes * 2) - glyphHeadroom);
        }
    }
    public Guid DeviceId => Triangles.DeviceId;
    public GpuMeshUploadDiagnostics MeshDiagnostics => Triangles.MeshDiagnostics;
    public string TriangleBackend => "Native Metal GPU 2D / indexed basic mesh + industrial scene3D";
    public GpuScene3DCapabilities SceneCapabilities => Triangles.SceneCapabilities;

    public bool CanImport(GpuSurfaceDescriptor d) => !_disposed && _triangleDevice is not null && _triangleDevice.CanImport(d);
    public IGpuSurfaceLease CreateGpuSurface(int width, int height) => Triangles.CreateGpuSurface(width, height);
    public void RenderTriangles(GpuSurfaceWriteFrame target, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent) => Triangles.RenderTriangles(target, batches, viewProjection, transparent);
    public void RenderScene(GpuSurfaceWriteFrame target, GpuScene3DSubmission submission, bool transparent) => Triangles.RenderScene(target, submission, transparent);
    public Exception? BackgroundRenderError=>_triangleDevice?.BackgroundRenderError;
    public event EventHandler? BackgroundCapacityAvailable
    { add=>Triangles.BackgroundCapacityAvailable+=value; remove { if(_triangleDevice is not null)_triangleDevice.BackgroundCapacityAvailable-=value; } }
    public bool TryRecordTriangles(GpuSurfaceWriteFrame target,IReadOnlyList<GpuTriangleBatch> batches,Matrix4x4 matrix,
        bool transparent,out Task<IGpuTriangleSubmission>? result)=>Triangles.TryRecordTriangles(target,batches,matrix,transparent,out result);
    public bool TryRecordScene(GpuSurfaceWriteFrame target, GpuScene3DSubmission submission, bool transparent, out Task<IGpuTriangleSubmission>? result)
        => Triangles.TryRecordScene(target, submission, transparent, out result);
    internal bool DrawGpuSurface(MetalDrawingSession session, IGpuSurfaceLease lease, Rect destination)
    {
        if (!CanImport(lease.Descriptor) || !lease.TryAcquireRead(out var read))
            return false;
        using (read)
        {
            var t = read!.GetResource<MetalTriangleDevice.Target>();
            if (t.Owner != Triangles || t.Retired)
                return false;
            session.ImportTriangle(new Texture(t.Color, (int)t.Color.Width, (int)t.Color.Height), destination);
            return true;
        }
    }
}

internal sealed unsafe partial class MetalDrawingSession : IGpuSurfaceDrawingContext
{
    internal void ImportTriangle(MetalDrawingBackend.Texture texture, Rect destination)
    {
        Flush();
        Quad(destination, new MicroSugar.Mxui.Media.Color(255, 255, 255, 255), 6, texture: texture);
        Flush();
    }

    public bool DrawGpuSurface(IGpuSurfaceLease lease, Rect destination)
    {
        Check();
        return _device.DrawGpuSurface(this, lease, destination);
    }
}
