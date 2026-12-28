#if MXUI_WEBGL2 || MXUI_WASM_SKIA
using System.Numerics;
using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
#if MXUI_WEBGL2
namespace MicroSugar.Mxui.Wasm.Rendering.WebGL2;
public sealed partial class WasmWebGl2DrawingHost : IGpuScene3DTransferSurfaceFeature, IGpuTriangleTransferControlFeature
#else
namespace MicroSugar.Mxui.Wasm.Rendering.Skia;
public sealed partial class WasmSkiaGpuDrawingHost : IGpuScene3DTransferSurfaceFeature, IGpuTriangleTransferControlFeature
#endif
{
    private JSObject? _triangleWorker;
    private JSObject? _triangleMetrics;
    private long _triangleEpoch;
    private bool _profileTransfer;
    private bool _triangleRetryPending;
    private bool CanRetryTriangleWorker => _triangleStatus.CanRetry &&
        _triangleStatus.State is GpuTriangleTransferState.Failed or GpuTriangleTransferState.Unavailable;
    private GpuTriangleTransferStatus _triangleStatus = new();
    public event EventHandler? BackgroundCapacityAvailable;
    public event EventHandler? TriangleTransferStateChanged;
    public Exception? BackgroundRenderError { get; private set; }
    public GpuTriangleTransferStatus TriangleTransferStatus { get { Check(); return _triangleStatus; } }
    public bool IsTransferProfilingEnabled
    {
        get { Check(); return _profileTransfer; }
        set
        {
            Check(); _profileTransfer = value;
            if (value || _triangleMetrics is not null) WorkerTriangleInterop.Profiling(TransferMetrics, value);
        }
    }
    private JSObject TransferMetrics => _triangleMetrics ??= WorkerTriangleInterop.CreateMetrics();
    public GpuTriangleTransferDiagnostics TriangleTransferDiagnostics
    {
        get
        {
            Check(); if (_triangleMetrics is null) return new();
            using var d = WorkerTriangleInterop.Metrics(_triangleMetrics);
            long Count(string key) => (long)d.GetPropertyAsDouble(key);
            return new(Count("workers"), Count("pending"), Count("bitmaps"), Count("bitmapBytes"),
                Count("transferredFrames"), Count("importedFrames"), Count("busyFrames"), Count("discardedFrames"),
                Count("restarts"), Count("failures"), Count("profiledRecordings"), Count("profiledImports"),
                d.GetPropertyAsDouble("queueMilliseconds"), d.GetPropertyAsDouble("renderMilliseconds"),
                d.GetPropertyAsDouble("snapshotMilliseconds"), d.GetPropertyAsDouble("recordRoundTripMilliseconds"),
                d.GetPropertyAsDouble("clientWaitMilliseconds"), d.GetPropertyAsDouble("importMilliseconds"));
        }
    }
    private void EnsureTriangleWorker()
    {
        if (_triangleWorker is not null) return;
        _triangleRetryPending = false;
        _triangleEpoch++;
        _triangleWorker = WorkerTriangleInterop.Create(OnTriangleWorkerChanged, TransferMetrics);
        OnTriangleWorkerChanged();
    }
    private void OnTriangleWorkerChanged()
    {
        if (_disposed || _disposing || _triangleWorker is null) return;
        using var s = WorkerTriangleInterop.Status(_triangleWorker);
        if (!Enum.TryParse<GpuTriangleTransferState>(s.GetPropertyAsString("state"), out var state)
            || !Enum.TryParse<GpuTriangleTransferFailure>(s.GetPropertyAsString("code"), out var code))
            throw new InvalidOperationException("Invalid triangle transfer status protocol.");
        var supported = s.GetPropertyAsInt32("supported");
        _triangleStatus = new(state, supported < 0 ? null : supported == 1, code,
            s.GetPropertyAsString("reason"), s.GetPropertyAsBoolean("canRetry"), _triangleEpoch);
        BackgroundRenderError = state is GpuTriangleTransferState.Failed or GpuTriangleTransferState.Unavailable
            ? new GpuTriangleTransferException(_triangleStatus) : null;
        TriangleTransferStateChanged?.Invoke(this, EventArgs.Empty);
        // Idle worker failures must also wake a surface with no pending recording.
        BackgroundCapacityAvailable?.Invoke(this, EventArgs.Empty);
    }
    public async Task<GpuTriangleTransferStatus> ProbeTriangleTransferAsync()
    {
        Check(); EnsureTriangleWorker(); var worker = _triangleWorker!;
        using var result = await WorkerTriangleInterop.Ready(worker);
        return _triangleStatus; // A late probe never overwrites a newer retry epoch.
    }
    public void RetryTriangleTransfer()
    {
        Check();
        if (!_triangleRetryPending && !CanRetryTriangleWorker) return;
        if (_inFrame) throw new InvalidOperationException("Retry triangle transfer outside a GPU frame.");
        WorkerTriangleInterop.Restart(TransferMetrics);
        ResetTriangleWorker(); EnsureTriangleWorker();
    }

    public bool TryRecordTriangles(GpuSurfaceWriteFrame target, IReadOnlyList<GpuTriangleBatch> batches,
        Matrix4x4 viewProjection, bool transparent, out Task<IGpuTriangleSubmission>? completion)
    {
        Check(); completion = null;
        var r = target.GetResource<WasmMeshResource>();
        if (r.DeviceId != DeviceId || r.Generation != Info.Generation)
            throw new NotSupportedException("Use a current UI-owned triangle target.");
        EnsureTriangleWorker();
        if (BackgroundRenderError is { } failure) throw failure;
        if (!WorkerTriangleInterop.HasCapacity(_triangleWorker!, true)) return false;
        // Serialize on the owner. No borrowed heap view or UI GPU handle enters
        // the worker; JS sends only dimensions and an immutable packet string.
        completion = RecordCopiedFrame(_triangleWorker!, r,
            GpuTrianglePacket.Serialize(batches, viewProjection), transparent);
        return true;
    }

    public bool TryRecordScene(GpuSurfaceWriteFrame target, GpuScene3DSubmission submission,
        bool transparent, out Task<IGpuTriangleSubmission>? completion)
    {
        Check(); ArgumentNullException.ThrowIfNull(submission); completion = null;
        var r = target.GetResource<WasmMeshResource>();
        if (r.DeviceId != DeviceId || r.Generation != Info.Generation)
            throw new NotSupportedException("Use a current UI-owned triangle target.");
        EnsureTriangleWorker();
        if (BackgroundRenderError is { } failure) throw failure;
        if (!WorkerTriangleInterop.HasCapacity(_triangleWorker!, true)) return false;
        completion = RecordCopiedSceneFrame(_triangleWorker!, r,
            GpuScene3DBinaryPacket.Serialize(submission, transparent), transparent);
        return true;
    }

    private async Task<IGpuTriangleSubmission> RecordCopiedSceneFrame(JSObject worker, WasmMeshResource target,
        byte[] packet, bool transparent)
    {
        try
        {
            var frame = await WorkerTriangleInterop.RecordScene(worker, target.Target, packet, transparent);
            try { return new CopiedSubmission(this, worker, target, frame); }
            catch
            {
                try { WorkerTriangleInterop.Release(frame); } finally { frame.Dispose(); }
                throw;
            }
        }
        catch (Exception error)
        {
            if (!_disposed && ReferenceEquals(worker, _triangleWorker) && BackgroundRenderError is GpuTriangleTransferException failure)
                throw new GpuTriangleTransferException(failure.Status, error);
            throw;
        }
    }
    private async Task<IGpuTriangleSubmission> RecordCopiedFrame(JSObject worker, WasmMeshResource target,
        string packet, bool transparent)
    {
        try
        {
            var frame = await WorkerTriangleInterop.Record(worker, target.Target, packet, transparent);
            try { return new CopiedSubmission(this, worker, target, frame); }
            catch
            {
                try { WorkerTriangleInterop.Release(frame); } finally { frame.Dispose(); }
                throw;
            }
        }
        catch (Exception error)
        {
            if (!_disposed && ReferenceEquals(worker, _triangleWorker) && BackgroundRenderError is GpuTriangleTransferException failure)
                throw new GpuTriangleTransferException(failure.Status, error);
            throw;
        }
    }
    private void ResetTriangleWorker()
    {
        _triangleRetryPending = false;
        var worker = _triangleWorker; _triangleWorker = null; BackgroundRenderError = null;
        _triangleStatus = new(_disposing ? GpuTriangleTransferState.Disposed : GpuTriangleTransferState.Idle, epoch: _triangleEpoch);
        try
        {
            if (worker is not null)
            {
                try { WorkerTriangleInterop.Dispose(worker); } finally { worker.Dispose(); }
            }
        }
        finally
        {
            if (_disposing)
            {
                _triangleMetrics?.Dispose(); _triangleMetrics = null;
                TriangleTransferStateChanged = null; BackgroundCapacityAvailable = null;
            }
            else TriangleTransferStateChanged?.Invoke(this, EventArgs.Empty);
        }
    }
    private sealed class CopiedSubmission : IGpuTriangleSubmission
    {
        private readonly WasmMeshResource _target;
        private readonly JSObject _worker;
#if MXUI_WEBGL2
        private readonly WasmWebGl2DrawingHost _owner;
        internal CopiedSubmission(WasmWebGl2DrawingHost owner, JSObject worker, WasmMeshResource target, JSObject frame)
#else
        private readonly WasmSkiaGpuDrawingHost _owner;
        internal CopiedSubmission(WasmSkiaGpuDrawingHost owner, JSObject worker, WasmMeshResource target, JSObject frame)
#endif
        {
            _owner = owner; _worker = worker; _target = target; _frame = frame;
            using var m = frame.GetPropertyAsJSObject("diagnostics")!;
            MeshDiagnostics = new((long)m.GetPropertyAsDouble("geometryUploads"), (long)m.GetPropertyAsDouble("textureUploads"),
                (long)m.GetPropertyAsDouble("uploadedBytes"), (long)m.GetPropertyAsDouble("cacheHits"),
                (long)m.GetPropertyAsDouble("evictions"), (long)m.GetPropertyAsDouble("residentBytes"),
                (int)m.GetPropertyAsDouble("residentResources"), m.GetPropertyAsDouble("lastDecodeMs"),
                m.GetPropertyAsDouble("lastUploadMs"), m.GetPropertyAsDouble("lastEncodeMs"));
        }
        private JSObject? _frame;
        public GpuMeshUploadDiagnostics MeshDiagnostics { get; }
        public void Complete(GpuSurfaceWriteFrame target)
        {
            _owner.Check();
            if (_frame is null) throw new ObjectDisposedException(nameof(CopiedSubmission));
            if (!ReferenceEquals(target.GetResource<WasmMeshResource>(), _target)
                || _target.Generation != _owner.Info.Generation || !ReferenceEquals(_worker, _owner._triangleWorker))
                throw new InvalidOperationException("Foreign or retired worker triangle submission.");
            try { WorkerTriangleInterop.Import(_worker, _frame, _target.Target); }
            catch (Exception error) when (_owner.BackgroundRenderError is GpuTriangleTransferException)
            { throw new GpuTriangleTransferException(((GpuTriangleTransferException)_owner.BackgroundRenderError).Status, error); }
            Dispose();
        }
        public void Dispose()
        {
            var frame = _frame; _frame = null;
            if (frame is null) return;
            try { WorkerTriangleInterop.Release(frame); }
            finally
            {
                frame.Dispose();
                if (!_owner._disposed && !_owner._disposing) _owner.BackgroundCapacityAvailable?.Invoke(_owner, EventArgs.Empty);
            }
        }
    }
}
internal static partial class WorkerTriangleInterop
{
    [JSImport("createMeshWorker", WasmDrawingInterop.Module)]
    internal static partial JSObject Create([JSMarshalAs<JSType.Function>] Action changed, JSObject metrics);
    [JSImport("createMeshTransferMetrics", WasmDrawingInterop.Module)] internal static partial JSObject CreateMetrics();
    [JSImport("getTransferDiagnostics", WasmDrawingInterop.Module)] internal static partial JSObject Metrics(JSObject metrics);
    [JSImport("setMeshTransferProfiling", WasmDrawingInterop.Module)] internal static partial void Profiling(JSObject metrics, bool enabled);
    [JSImport("noteMeshTransferRestart", WasmDrawingInterop.Module)] internal static partial void Restart(JSObject metrics);
    [JSImport("getMeshWorkerStatus", WasmDrawingInterop.Module)] internal static partial JSObject Status(JSObject worker);
    [JSImport("whenMeshWorkerReady", WasmDrawingInterop.Module)]
    [return: JSMarshalAs<JSType.Promise<JSType.Object>>] internal static partial Task<JSObject> Ready(JSObject worker);
    [JSImport("meshWorkerHasCapacity", WasmDrawingInterop.Module)] internal static partial bool HasCapacity(JSObject worker, bool recordBusy);
    [JSImport("recordMeshWorker", WasmDrawingInterop.Module)]
    [return: JSMarshalAs<JSType.Promise<JSType.Object>>]
    internal static partial Task<JSObject> Record(JSObject worker, JSObject target, string packet, bool transparent);
    [JSImport("recordSceneWorker", WasmDrawingInterop.Module)]
    [return: JSMarshalAs<JSType.Promise<JSType.Object>>]
    internal static partial Task<JSObject> RecordScene(JSObject worker, JSObject target, byte[] packet, bool transparent);
    [JSImport("importMeshWorkerFrame", WasmDrawingInterop.Module)] internal static partial void Import(JSObject worker, JSObject frame, JSObject target);
    [JSImport("releaseMeshWorkerFrame", WasmDrawingInterop.Module)] internal static partial void Release(JSObject frame);
    [JSImport("disposeMeshWorker", WasmDrawingInterop.Module)] internal static partial void Dispose(JSObject worker);
}
#endif
