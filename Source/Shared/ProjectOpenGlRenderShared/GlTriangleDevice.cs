using System.Numerics;
using MicroSugar.Mxui.Rendering.Composition;

#if MXUI_3D_GL
namespace MicroSugar.Mxui.Rendering.ThreeD.OpenGL;
#elif MXUI_SKIA_GPU
namespace MicroSugar.Mxui.Rendering.Skia.Gpu;
#elif MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif
internal sealed unsafe class GlTriangleDevice : IGpuScene3DSurfaceFeature, IGpuMeshDiagnosticsFeature, IGpuBackgroundScene3DSurfaceFeature, IDisposable
{
    internal sealed record Texture(uint Handle, int Width, int Height, int BytesPerPixel = 4)
    {
        internal long Bytes => (long)Width * Height * BytesPerPixel;
    }

    internal sealed record Target(Texture Texture, uint Framebuffer, uint Stencil, Rect Bounds);
    public GpuMeshUploadDiagnostics MeshDiagnostics => _triangles?.Diagnostics ?? _emptyDiagnostics;
    private readonly GpuMeshUploadDiagnostics _emptyDiagnostics = new();
    private readonly GlApi Gl;
    private readonly long MaximumTextureBytes;
    private readonly Func<long> _otherBytes;
    private bool _disposed;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    internal long Bytes => _triangleTargets.Sum(t => t.Target.Texture.Bytes) + _triangleDepthBytes;

    internal GlTriangleDevice(GlApi gl, long budget, Func<long>? otherBytes = null)
    {
        Gl = gl;
        MaximumTextureBytes = budget;
        _otherBytes = otherBytes ?? (() => 0);
    }

    private void Check()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_thread != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Use the owning GL context thread.");
    }

    private void ReleaseTarget(Target target)
    {
        var f = target.Framebuffer;
        var d = target.Stencil;
        var t = target.Texture.Handle;
        Gl.DeleteFramebuffers(1, &f);
        Gl.DeleteRenderbuffers(1, &d);
        Gl.DeleteTextures(1, &t);
    }

    private void ReleaseTexture(Texture texture)
    {
        var t = texture.Handle;
        Gl.DeleteTextures(1, &t);
    }

    private Texture CreateTexture(int width, int height, bool half = false)
    {
        if (width > Gl.Integer(0x0d33) || height > Gl.Integer(0x0d33))
            throw new NotSupportedException("GL mesh texture dimension exceeded.");
        uint t = 0;
        Gl.GenTextures(1, &t);
        if (t == 0)
            throw new InvalidOperationException("GL mesh color allocation failed.");
        try
        {
            Gl.ActiveTexture(0x84c0);
            Gl.BindTexture(0x0de1, t);
            Gl.BindBuffer(0x88ec, 0);
            Gl.TexParameteri(0x0de1, 0x2801, 0x2601);
            Gl.TexParameteri(0x0de1, 0x2800, 0x2601);
            Gl.TexParameteri(0x0de1, 0x2802, 0x812f);
            Gl.TexParameteri(0x0de1, 0x2803, 0x812f);
            Gl.TexImage2D(0x0de1, 0, half ? 0x881a : 0x8058, width, height, 0, 0x1908, half ? 0x140bu : 0x1401u, null);
            Gl.CheckError();
            return new(t, width, height, half ? 8 : 4);
        }
        catch
        {
            Gl.DeleteTextures(1, &t);
            throw;
        }
    }

    internal sealed class TriangleTarget(GlTriangleDevice owner, Target target)
    {
        internal readonly GlTriangleDevice Owner = owner;
        internal readonly Target Target = target;
        internal bool Retired;
    }

    private readonly Guid _triangleDevice = Guid.NewGuid();
    private readonly HashSet<TriangleTarget> _triangleTargets = new();
    private readonly List<TriangleTarget> _triangleRetired = new();
    private GlTrianglePipeline? _triangles;
    private GlBackgroundTriangleRenderer? _background;
    private Func<IGlWorkerContext>? _contextFactory;
    internal void ConfigureBackgroundContext(Func<IGlWorkerContext> factory)
    { Check(); if (_background is not null) throw new InvalidOperationException("Configure before creating the worker."); _contextFactory = factory ?? throw new ArgumentNullException(nameof(factory)); }
    public event EventHandler? BackgroundCapacityAvailable;
    public Exception? BackgroundRenderError => _background?.RenderError;
    public bool TryRecordTriangles(GpuSurfaceWriteFrame frame,IReadOnlyList<GpuTriangleBatch> batches,Matrix4x4 matrix,bool transparent,out Task<IGpuTriangleSubmission>? completion)
    {
        Check();var target=frame.GetResource<TriangleTarget>();
        if(target.Owner!=this || target.Retired)throw new NotSupportedException("Use the original live GL target.");
        if(_background is null){_background=new(Gl, _contextFactory);_background.CapacityAvailable+=()=>BackgroundCapacityAvailable?.Invoke(this,EventArgs.Empty);}
        return _background.TryRecord(frame,target,batches,matrix,transparent,out completion);
    }
    public bool TryRecordScene(GpuSurfaceWriteFrame frame, GpuScene3DSubmission submission, bool transparent, out Task<IGpuTriangleSubmission>? completion)
    {
        Check();
        ArgumentNullException.ThrowIfNull(submission);
        var target = frame.GetResource<TriangleTarget>();
        if (target.Owner != this || target.Retired) throw new NotSupportedException("Use the original live GL target.");
        if (_background is null) { _background = new(Gl, _contextFactory); _background.CapacityAvailable += () => BackgroundCapacityAvailable?.Invoke(this, EventArgs.Empty); }
        return _background.TryRecordScene(frame, target, submission, transparent, out completion);
    }
    private long _triangleDepthBytes;
    public GpuBackend GpuBackend => GpuBackend.OpenGL;
    public Guid DeviceId => _triangleDevice;
    public string TriangleBackend => "GL ordered-queue indexed basic mesh + industrial scene3D";
    public GpuScene3DCapabilities SceneCapabilities => new(
        supportsLines: true, supportsPoints: true, supportsInstancing: Gl.DrawElementsInstanced != null,
        supportsClipPlanes: true, supportsPbrLighting: true, supportsWireframe: !Gl.IsEs,
        supportsBinaryPacket: false, maxClipPlanes: 6, maxLights: 4,
        supportsShadows: true, supportsNormalMaps: true);

    public bool CanImport(GpuSurfaceDescriptor d) => !_disposed && d.Backend == GpuBackend && d.DeviceId == DeviceId && d.QueueId == DeviceId && d.Generation == 0 && ((d.Format == GpuPixelFormat.Rgba8 && d.ColorSpace == GpuColorSpace.Srgb) || (d.Format == GpuPixelFormat.Rgba16Float && d.ColorSpace == GpuColorSpace.ExtendedLinearSrgb)) && d.AlphaMode == GpuAlphaMode.Premultiplied && d.Origin == GpuSurfaceOrigin.BottomLeft;
    public IGpuSurfaceLease CreateGpuSurface(int width, int height) => CreateGpuSurface(width, height, GpuPixelFormat.Rgba8, GpuColorSpace.Srgb);
    internal IGpuSurfaceLease CreateGpuSurface(int width, int height, GpuPixelFormat format, GpuColorSpace colorSpace)
    {
        var half = format == GpuPixelFormat.Rgba16Float && colorSpace == GpuColorSpace.ExtendedLinearSrgb;
        if (!half && (format != GpuPixelFormat.Rgba8 || colorSpace != GpuColorSpace.Srgb)) throw new NotSupportedException("Unsupported GL allocation precision/space pair.");
        Check();
        DrainTriangleTargets();
        var state = new GlBorrowedState(Gl);
        Texture? texture = null;
        uint fbo = 0, depth = 0;
        var extra = checked((long)width * height * 4);
        try
        {
            if (width <= 0 || height <= 0 || extra * (half ? 3 : 2) > MaximumTextureBytes - Bytes - _otherBytes())
                throw new InvalidOperationException("GL mesh depth budget exceeded.");
            texture = CreateTexture(width, height, half);
            if (Bytes + _otherBytes() + texture.Bytes + extra > MaximumTextureBytes)
                throw new InvalidOperationException("GL mesh target budget exceeded.");
            Gl.GenFramebuffers(1, &fbo);
            Gl.BindFramebuffer(0x8d40, fbo);
            Gl.FramebufferTexture2D(0x8d40, 0x8ce0, 0x0de1, texture.Handle, 0);
            Gl.GenRenderbuffers(1, &depth);
            Gl.BindRenderbuffer(0x8d41, depth);
            Gl.RenderbufferStorage(0x8d41, 0x88f0, width, height);
            Gl.FramebufferRenderbuffer(0x8d40, 0x821a, 0x8d41, depth);
            if (fbo == 0 || depth == 0 || Gl.CheckFramebufferStatus(0x8d40) != 0x8cd5)
                throw new InvalidOperationException("GL mesh target incomplete.");
            Gl.CheckError();
            var resource = new TriangleTarget(this, new(texture, fbo, depth, new(0, 0, width, height)));
            _triangleTargets.Add(resource);
            _triangleDepthBytes += extra;
            var d = new GpuSurfaceDescriptor(GpuBackend, DeviceId, 0, width, height, format, colorSpace: colorSpace, origin: GpuSurfaceOrigin.BottomLeft);
            return new GpuSurfaceLease<TriangleTarget>(d, resource, RetireTriangleTarget, () => !_disposed && !resource.Retired, new OrderedGpuQueueSynchronization());
        }
        catch
        {
            if (fbo != 0)
                Gl.DeleteFramebuffers(1, &fbo);
            if (depth != 0)
                Gl.DeleteRenderbuffers(1, &depth);
            if (texture is not null)
                ReleaseTexture(texture);
            throw;
        }
        finally
        {
            state.Restore();
        }
    }

    private void RetireTriangleTarget(TriangleTarget target)
    {
        target.Retired = true;
        // Dispose may run outside a native render callback: delete only with the host's context current.
        if (!_disposed)
            _triangleRetired.Add(target);
    }

    internal void DrainTriangleTargets()
    {
        foreach (var t in _triangleRetired)
            if (_triangleTargets.Remove(t))
            {
                ReleaseTarget(t.Target);
                _triangleDepthBytes -= (long)t.Target.Texture.Width * t.Target.Texture.Height * 4;
            }

        _triangleRetired.Clear();
    }

    public void RenderTriangles(GpuSurfaceWriteFrame frame, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent)
    {
        Check();
        ArgumentNullException.ThrowIfNull(batches);
        var target = frame.GetResource<TriangleTarget>();
        if (target.Owner != this || target.Retired)
            throw new NotSupportedException("Mesh target belongs to another GL device.");
        DrainTriangleTargets();
        var state = new GlBorrowedState(Gl);
        try
        {
            (_triangles ??= new(Gl)).Draw(target.Target.Framebuffer, target.Target.Texture.Width, target.Target.Texture.Height, batches, viewProjection, transparent);
        }
        finally
        {
            state.Restore();
        }
    }

    public void RenderScene(GpuSurfaceWriteFrame frame, GpuScene3DSubmission submission, bool transparent)
    {
        Check();
        ArgumentNullException.ThrowIfNull(submission);
        var target = frame.GetResource<TriangleTarget>();
        if (target.Owner != this || target.Retired)
            throw new NotSupportedException("Mesh target belongs to another GL device.");
        DrainTriangleTargets();
        var state = new GlBorrowedState(Gl);
        try
        {
            (_triangles ??= new(Gl)).DrawScene(target.Target.Framebuffer, target.Target.Texture.Width, target.Target.Texture.Height, submission, transparent);
        }
        finally
        {
            state.Restore();
        }
    }

    internal void WithTarget(GpuSurfaceWriteFrame frame, Action<int, int> draw)
    {
        Check();
        var target = frame.GetResource<TriangleTarget>();
        if (target.Owner != this || target.Retired) throw new NotSupportedException("Use the original live GL target.");
        var state = new GlBorrowedState(Gl);
        try
        {
            Gl.BindFramebuffer(0x8d40, target.Target.Framebuffer);
            draw(target.Target.Texture.Width, target.Target.Texture.Height);
        }
        finally { state.Restore(); }
    }

    private void ReleaseTriangles(bool abandoned)
    {
        _background?.Dispose();_background=null;
        if (abandoned)
            _triangles?.Abandon();
        else
        {
            _triangles?.Dispose();
            foreach (var t in _triangleTargets)
                ReleaseTarget(t.Target);
        }

        foreach (var t in _triangleTargets)
            t.Retired = true;
        _triangles = null;
        _triangleTargets.Clear();
        _triangleRetired.Clear();
        _triangleDepthBytes = 0;
    }

    internal void Abandon()
    {
        if (_disposed)
            return;
        ReleaseTriangles(true);
        _disposed = true;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        Check();
        ReleaseTriangles(false);
        _disposed = true;
    }
}
