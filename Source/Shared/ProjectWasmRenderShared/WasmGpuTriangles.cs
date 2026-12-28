#if MXUI_WEBGL2 || MXUI_WASM_SKIA
using System.Numerics;
using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
#if MXUI_WEBGL2
namespace MicroSugar.Mxui.Wasm.Rendering.WebGL2;
public sealed partial class WasmWebGl2DrawingHost : IGpuScene3DSurfaceFeature, IGpuMeshDiagnosticsFeature, IGpuTriangleSurfaceLimitsFeature
#else
namespace MicroSugar.Mxui.Wasm.Rendering.Skia;
public sealed partial class WasmSkiaGpuDrawingHost : IGpuScene3DSurfaceFeature, IGpuMeshDiagnosticsFeature, IGpuTriangleSurfaceLimitsFeature
#endif
{
    // Keep headroom for the UI glyph/image/effect cache in the shared 64 MiB budget.
    public int MaximumTrianglePixelDimension => 2048;
    public long MaximumTrianglePoolBytes => 48L * 1024 * 1024;
    public GpuMeshUploadDiagnostics MeshDiagnostics
    {
        get { Check(); using var s = TriangleInterop.Diagnostics(Canvas); return new(
            (long)s.GetPropertyAsDouble("geometryUploads"), (long)s.GetPropertyAsDouble("textureUploads"),
            (long)s.GetPropertyAsDouble("uploadedBytes"), (long)s.GetPropertyAsDouble("cacheHits"),
            (long)s.GetPropertyAsDouble("evictions"), (long)s.GetPropertyAsDouble("residentBytes"),
            (int)s.GetPropertyAsDouble("residentResources"), s.GetPropertyAsDouble("lastDecodeMs"),
            s.GetPropertyAsDouble("lastUploadMs"), s.GetPropertyAsDouble("lastEncodeMs")); }
    }
    private Guid _meshDevice = Guid.NewGuid();
    public Guid DeviceId => _meshDevice;
    public GpuBackend GpuBackend => GpuBackend.OpenGL;
    public string TriangleBackend => BackendName + " / indexed basic mesh + binary industrial scene3D";
    public GpuScene3DCapabilities SceneCapabilities => new(
        supportsLines: true, supportsPoints: true, supportsInstancing: true,
        supportsClipPlanes: true, supportsPbrLighting: true, supportsWireframe: false,
        supportsBinaryPacket: true, maxClipPlanes: 6, maxLights: 4,
        supportsShadows: true, supportsNormalMaps: true);
    public bool CanImport(GpuSurfaceDescriptor d) => !_disposed && d.Backend == GpuBackend && d.DeviceId == DeviceId && d.QueueId == DeviceId && d.Generation == Info.Generation && d.Format == GpuPixelFormat.Rgba8 && d.Origin == GpuSurfaceOrigin.BottomLeft && d.AlphaMode == GpuAlphaMode.Premultiplied;
    public IGpuSurfaceLease CreateGpuSurface(int width,int height)
    {
        Check(); var generation=Info.Generation; var resource=new WasmMeshResource(TriangleInterop.Create(Canvas,width,height), DeviceId, generation);
        return new GpuSurfaceLease<WasmMeshResource>(new(GpuBackend,DeviceId,generation,width,height,GpuPixelFormat.Rgba8,origin:GpuSurfaceOrigin.BottomLeft),resource,r=>{try{TriangleInterop.Release(r.Target);}finally{r.Target.Dispose();}},()=>!_disposed&&DeviceId==resource.DeviceId&&Info.Generation==generation,new OrderedGpuQueueSynchronization());
    }
    public void RenderTriangles(GpuSurfaceWriteFrame target,IReadOnlyList<GpuTriangleBatch> batches,Matrix4x4 viewProjection,bool transparent)
    { Check(); var r=target.GetResource<WasmMeshResource>();if(r.DeviceId!=DeviceId||r.Generation!=Info.Generation)throw new NotSupportedException("Use a current same-device mesh target.");TriangleInterop.Render(r.Target,GpuTrianglePacket.Serialize(batches,viewProjection),transparent); }
    public void RenderScene(GpuSurfaceWriteFrame target,GpuScene3DSubmission submission,bool transparent)
    { Check(); ArgumentNullException.ThrowIfNull(submission); var r=target.GetResource<WasmMeshResource>();if(r.DeviceId!=DeviceId||r.Generation!=Info.Generation)throw new NotSupportedException("Use a current same-device mesh target.");TriangleInterop.RenderScene(r.Target,GpuScene3DBinaryPacket.Serialize(submission,transparent),transparent); }
}
internal sealed record WasmMeshResource(JSObject Target, Guid DeviceId, long Generation);
internal static partial class TriangleInterop
{
    [JSImport("getMeshDiagnostics",WasmDrawingInterop.Module)]internal static partial JSObject Diagnostics(JSObject canvas);
    [JSImport("createMeshTarget",WasmDrawingInterop.Module)]internal static partial JSObject Create(JSObject canvas,int width,int height);
    [JSImport("disposeMeshTarget",WasmDrawingInterop.Module)]internal static partial void Release(JSObject target);
    [JSImport("renderMesh",WasmDrawingInterop.Module)]internal static partial void Render(JSObject target,string packet,bool transparent);
    [JSImport("renderScene",WasmDrawingInterop.Module)]internal static partial void RenderScene(JSObject target,byte[] packet,bool transparent);
    [JSImport("drawMesh",WasmDrawingInterop.Module)]internal static partial void Draw(JSObject session,JSObject target,double x,double y,double width,double height);
}
internal sealed partial class WasmDrawingSession : IGpuSurfaceDrawingContext
{
    public bool DrawGpuSurface(IGpuSurfaceLease lease,Rect destination)
    {
        CheckAccess(); if(lease.Descriptor.DeviceId!=_gpuDeviceId||lease.Descriptor.Generation!=_generation||!lease.IsValid||!lease.TryAcquireRead(out var read))return false;
        using(read){var t=read!.GetResource<WasmMeshResource>();TriangleInterop.Draw(ImmediateSession,t.Target,destination.X,destination.Y,destination.Width,destination.Height);return true;}
    }
}
#endif

