using Metal;
using System.Numerics;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering.Metal;
internal sealed class MetalTriangleDevice : IGpuScene3DSurfaceFeature, IGpuMeshDiagnosticsFeature, IGpuBackgroundScene3DSurfaceFeature, IGpuTransientDepthFeature, IDisposable
{
#if MXUI_METAL_IOS
    private const MTLStorageMode MemorylessStorage = MTLStorageMode.Memoryless;
#else
    // MTLResource.h defines this value since macOS 11. The .NET 10 binding
    // marks the named member iOS-only. Apple GPU family support is checked below.
    private const MTLStorageMode MemorylessStorage = (MTLStorageMode)3;
#endif

    internal sealed class Target(MetalTriangleDevice owner, IMTLTexture color, IMTLTexture depth)
    {
        internal readonly MetalTriangleDevice Owner = owner;
        internal readonly IMTLTexture Color = color, Depth = depth;
        internal bool Retired;
        internal volatile bool Aborted;
        internal IGpuSurfaceLease? Lease;
        internal long Bytes { get; } = (long)color.Width * (long)color.Height *
            (depth.StorageMode == MemorylessStorage ? 4 : 8);
    }

    public bool UsesMemorylessDepth { get; private set; }
    public long SingleTargetBudgetBytes => UsesMemorylessDepth
        ? Math.Max(0, _budget - _otherBytes() - 2L * 1024 * 1024 * 4) : 0;

    private readonly IMTLDevice _device;
    private readonly IMTLCommandQueue _queue;
    private readonly Func<IMTLCommandBuffer?>? _frameCommand;
    private readonly Action? _beforeDraw;
    private readonly Action<Action<bool>>? _observeSubmission;
    private readonly Func<long> _otherBytes;
    private readonly long _budget;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private MetalTrianglePipeline? _pipeline;
    private readonly GpuMeshUploadDiagnostics _emptyDiagnostics = new();
    public GpuMeshUploadDiagnostics MeshDiagnostics => _pipeline?.Diagnostics ?? _emptyDiagnostics;
    private readonly HashSet<Target> _targets = new();
    private volatile bool _disposed;
    private MetalBackgroundTriangleRenderer? _background;
    public event EventHandler? BackgroundCapacityAvailable;
    public Exception? BackgroundRenderError=>_background?.RenderError;
    internal long Bytes => _targets.Sum(t => t.Bytes);
    public GpuBackend GpuBackend => GpuBackend.Metal;
    public Guid DeviceId { get; } = Guid.NewGuid();
    public string TriangleBackend => "Metal ordered-queue indexed basic mesh + industrial scene3D";
    public GpuScene3DCapabilities SceneCapabilities => GpuScene3DCapabilities.FullSoftwareCompiled;

    internal MetalTriangleDevice(IMTLDevice device, IMTLCommandQueue queue, long budget, Func<long> otherBytes, Func<IMTLCommandBuffer?>? frameCommand = null, Action? beforeDraw = null, Action<Action<bool>>? observeSubmission = null)
    {
        _device = device;
        UsesMemorylessDepth = device.SupportsFamily(MTLGpuFamily.Apple1);
        _queue = queue;
        _budget = budget;
        _otherBytes = otherBytes;
        _frameCommand = frameCommand;
        _beforeDraw = beforeDraw;
        _observeSubmission = observeSubmission;
    }

    private void Check()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_thread != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Use the owning Metal UI thread.");
    }

    public bool CanImport(GpuSurfaceDescriptor d) => !_disposed && d.Backend == GpuBackend && d.DeviceId == DeviceId && d.QueueId == DeviceId && d.Generation == 0 && d.Format == GpuPixelFormat.Bgra8 && d.AlphaMode == GpuAlphaMode.Premultiplied && d.Origin == GpuSurfaceOrigin.TopLeft;
    public IGpuSurfaceLease CreateGpuSurface(int w, int h)
    {
        Check();
        if (_targets.Count >= 64 || w <= 0 || h <= 0 || w > 4096 || h > 4096 || checked((long)w * h * (UsesMemorylessDepth ? 4 : 8)) > _budget - Bytes - _otherBytes())
            throw new InvalidOperationException("Metal mesh target budget exceeded.");
        IMTLTexture? color = null, depth = null;
        try
        {
            using var desc = MTLTextureDescriptor.CreateTexture2DDescriptor(MTLPixelFormat.BGRA8Unorm, (nuint)w, (nuint)h, false);
            desc.StorageMode = MTLStorageMode.Private;
            desc.Usage = MTLTextureUsage.RenderTarget | MTLTextureUsage.ShaderRead;
            color = _device.CreateTexture(desc) ?? throw new InvalidOperationException("Metal mesh color allocation failed.");
            using var dd = MTLTextureDescriptor.CreateTexture2DDescriptor(MTLPixelFormat.Depth32Float, (nuint)w, (nuint)h, false);
            dd.Usage = MTLTextureUsage.RenderTarget;
            if (UsesMemorylessDepth)
            {
                // Each pass clears depth on entry and discards it on exit.
                dd.StorageMode = MemorylessStorage;
                depth = _device.CreateTexture(dd);
                if (depth?.StorageMode != MemorylessStorage)
                {
                    UsesMemorylessDepth = false;
                    // Refit the whole pool before attempting private allocations.
                    throw new NotSupportedException("Memoryless depth unavailable for this target.");
                }
            }
            else
            {
                dd.StorageMode = MTLStorageMode.Private;
                depth = _device.CreateTexture(dd) ?? throw new InvalidOperationException("Metal mesh depth allocation failed.");
            }
            var target = new Target(this, color, depth);
            _targets.Add(target);
            return target.Lease = new GpuSurfaceLease<Target>(new(GpuBackend, DeviceId, 0, w, h), target, Release, () => !_disposed && !target.Retired && !target.Aborted, new OrderedGpuQueueSynchronization());
        }
        catch
        {
            color?.Dispose();
            depth?.Dispose();
            throw;
        }
    }

    public void RenderTriangles(GpuSurfaceWriteFrame writing, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent)
    {
        Check();
        var target = writing.GetResource<Target>();
        if (target.Owner != this || target.Retired || target.Aborted)
            throw new NotSupportedException("Use a current same-queue Metal target.");
        _beforeDraw?.Invoke();
        var command = _frameCommand?.Invoke();
        var ownsCommand = command is null;
        if (_frameCommand is not null && command is null)
            throw new InvalidOperationException("Render meshes inside the owning Metal frame.");
        command ??= _queue.CommandBuffer() ?? throw new InvalidOperationException("Metal mesh command buffer unavailable.");
        try
        {
            using var pass = new MTLRenderPassDescriptor();
            using var color = pass.ColorAttachments[0];
            color.Texture = target.Color;
            color.LoadAction = MTLLoadAction.Clear;
            color.StoreAction = MTLStoreAction.Store;
            color.ClearColor = new(0, 0, 0, transparent ? 0 : 1);
            using var depth = pass.DepthAttachment ?? throw new InvalidOperationException("Metal depth attachment unavailable.");
            depth.Texture = target.Depth;
            depth.LoadAction = MTLLoadAction.Clear;
            depth.StoreAction = MTLStoreAction.DontCare;
            depth.ClearDepth = 1;
            (_pipeline ??= new(_device)).Encode(command, pass, batches, viewProjection);
            if (ownsCommand)
                command.Commit();
        }
        finally
        {
            if (ownsCommand)
                command.Dispose();
        }
    }

    public void RenderScene(GpuSurfaceWriteFrame writing, GpuScene3DSubmission submission, bool transparent)
    {
        Check();
        ArgumentNullException.ThrowIfNull(submission);
        var target = writing.GetResource<Target>();
        if (target.Owner != this || target.Retired || target.Aborted)
            throw new NotSupportedException("Use a current same-queue Metal target.");
        _beforeDraw?.Invoke();
        var command = _frameCommand?.Invoke();
        var ownsCommand = command is null;
        if (_frameCommand is not null && command is null)
            throw new InvalidOperationException("Render scene3D inside the owning Metal frame.");
        command ??= _queue.CommandBuffer() ?? throw new InvalidOperationException("Metal scene command buffer unavailable.");
        try
        {
            using var pass = new MTLRenderPassDescriptor();
            using var color = pass.ColorAttachments[0];
            color.Texture = target.Color;
            color.LoadAction = MTLLoadAction.Clear;
            color.StoreAction = MTLStoreAction.Store;
            color.ClearColor = new(0, 0, 0, transparent ? 0 : 1);
            using var depth = pass.DepthAttachment ?? throw new InvalidOperationException("Metal depth attachment unavailable.");
            depth.Texture = target.Depth;
            depth.LoadAction = MTLLoadAction.Clear;
            depth.StoreAction = MTLStoreAction.DontCare;
            depth.ClearDepth = submission.ReversedZ ? 0 : 1;
            (_pipeline ??= new(_device)).EncodeScene(command, pass, submission);
            if (ownsCommand)
                command.Commit();
        }
        finally
        {
            if (ownsCommand)
                command.Dispose();
        }
    }

    public bool TryRecordTriangles(GpuSurfaceWriteFrame writing,IReadOnlyList<GpuTriangleBatch> batches,Matrix4x4 matrix,
        bool transparent,out Task<IGpuTriangleSubmission>? result)
    {
        Check();var target=writing.GetResource<Target>();
        if(target.Owner!=this||target.Retired||target.Aborted)throw new NotSupportedException("Use a current Metal target.");
        _beforeDraw?.Invoke();
        var pending=_frameCommand?.Invoke();
        if(_frameCommand is not null&&pending is null)throw new InvalidOperationException("Record inside an owning frame.");
        if(_background is null)
        {
            _background=new(_device,_queue,new(GpuBackend.Metal,DeviceId,DeviceId,0),()=>!_disposed);
            _background.CapacityAvailable+=()=>BackgroundCapacityAvailable?.Invoke(this,EventArgs.Empty);
        }
        // A draw may be published during CPU encoding of the enclosing frame.
        // If that native frame is then discarded, invalidate its producer target
        // rather than leaving an apparently readable texture with no GPU write.
        Action<Action<bool>>? observe = _observeSubmission is null ? null : callback =>
            _observeSubmission(submitted =>
            {
                if (!submitted) target.Aborted = true;
                callback(submitted);
            });
        return _background.TryRecord(target.Color,target.Depth,batches,matrix,transparent,pending,observe,(point,actualWriting)=>
        {
            Check();if(!ReferenceEquals(actualWriting,writing)||writing.GetResource<Target>()!=target||target.Retired||target.Aborted)throw new NotSupportedException("Stale Metal submission target.");
            _beforeDraw?.Invoke();_background.Wait(point,_frameCommand?.Invoke());
        },out result);
    }

    public bool TryRecordScene(GpuSurfaceWriteFrame writing, GpuScene3DSubmission submission, bool transparent, out Task<IGpuTriangleSubmission>? result)
    {
        Check();
        ArgumentNullException.ThrowIfNull(submission);
        var target = writing.GetResource<Target>();
        if (target.Owner != this || target.Retired || target.Aborted) throw new NotSupportedException("Use a current Metal target.");
        _beforeDraw?.Invoke();
        var pending = _frameCommand?.Invoke();
        if (_frameCommand is not null && pending is null) throw new InvalidOperationException("Record inside an owning frame.");
        if (_background is null)
        {
            _background = new(_device, _queue, new(GpuBackend.Metal, DeviceId, DeviceId, 0), () => !_disposed);
            _background.CapacityAvailable += () => BackgroundCapacityAvailable?.Invoke(this, EventArgs.Empty);
        }
        Action<Action<bool>>? observe = _observeSubmission is null ? null : callback =>
            _observeSubmission(submitted =>
            {
                if (!submitted) target.Aborted = true;
                callback(submitted);
            });
        return _background.TryRecordScene(target.Color, target.Depth, submission, transparent, pending, observe, (point, actualWriting) =>
        {
            Check();
            if (!ReferenceEquals(actualWriting, writing) || writing.GetResource<Target>() != target || target.Retired || target.Aborted)
                throw new NotSupportedException("Stale Metal submission target.");
            _beforeDraw?.Invoke();
            _background.Wait(point, _frameCommand?.Invoke());
        }, out result);
    }

    private void Release(Target t)
    {
        t.Retired = true;
        if (_targets.Remove(t))
        {
            t.Color.Dispose();
            t.Depth.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        Check();
        _background?.Dispose(); _background=null; BackgroundCapacityAvailable=null;
        _disposed = true;
        foreach (var t in _targets.ToArray())
            t.Lease!.Dispose();
        _pipeline?.Dispose();
    }
}
