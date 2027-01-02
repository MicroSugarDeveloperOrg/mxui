using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering.ThreeD;
/// <summary>Engine-independent producer into a GPU 2D host's ordered target.
/// Optional background rendering explicitly selects same-device submission or copied-frame transport.</summary>
public sealed class TriangleSurfaceSession : IRender3DSession, IRenderSurfaceContentChangeSource
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly Render3DViewportOptions _options;
    private volatile SynchronizationContext? _ownerContext;
    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _readerReturns = new();
    private bool _waitingForReader;
    private Action? _retry;
    private bool _deferred, _returningReaders;
    private readonly List<IGpuSurfaceLease> _slots = new();
    private readonly Action<Action>? _dispatch;
    private IGpuBackgroundTriangleSurfaceFeature? _background;
    private IGpuTriangleTransferSurfaceFeature? _transfer;
    private IGpuTriangleTransferControlFeature? _transferControl;
    private GpuTriangleTransferStatus? _lastTransferStatus;
    private long _transferEpoch;
    private bool _profileTransfer;
    public GpuTriangleTransferStatus? TransferStatus => _transferControl?.TriangleTransferStatus ?? _lastTransferStatus;
    public bool ProfileTransfer
    {
        get => _profileTransfer;
        set { Check(); _profileTransfer = value; if (_transferControl is not null) _transferControl.IsTransferProfilingEnabled = value; }
    }
    public GpuTriangleBackgroundTransport BackgroundTransport => _transport;
    public Task<GpuTriangleTransferStatus> ProbeTransferAsync()
    {
        Check();
        return _transferControl?.ProbeTriangleTransferAsync() ?? Task.FromResult(_lastTransferStatus ??
            new GpuTriangleTransferStatus(GpuTriangleTransferState.Unavailable, false,
                GpuTriangleTransferFailure.Unavailable, "No copied triangle control attached."));
    }
    public void RefreshTransferDiagnostics()
    {
        Check();
        if (_transferControl is null) return;
        _lastTransferStatus = _transferControl.TriangleTransferStatus;
        Diagnostics.TriangleTransfer = _transferControl.TriangleTransferDiagnostics;
    }
    private readonly GpuTriangleBackgroundTransport _transport;
    private Pending? _pending;
    private sealed class Pending(Task<IGpuTriangleSubmission> task,GpuSurfaceWriteFrame writing,IGpuSurfaceLease lease,long version,long began)
    {
        internal readonly Task<IGpuTriangleSubmission> Task=task;
        internal readonly GpuSurfaceWriteFrame Writing=writing;
        internal readonly IGpuSurfaceLease Lease=lease;
        internal readonly long Version=version,Began=began;
        internal readonly object Gate=new();internal bool Claimed;internal bool DispatchFailed;
    }
    private IGpuTriangleSurfaceFeature? _device;
    private RenderSurfaceInfo? _info;
    private IGpuSurfaceLease? _ready;
    private bool _dirty = true, _disposed;
    private long _version;
    private Camera3D _camera = Camera3D.Default;
    private IRender3DContent? _content = new Cube3DContent();
    public Render3DCapabilities Capabilities { get; private set; } = new("Shared GPU triangle surface", true, true, true);
    public Render3DFrameDiagnostics Diagnostics { get; } = new();

    public event EventHandler? FrameRequested;
    private event EventHandler? ContentChanged;
    event EventHandler? IRenderSurfaceContentChangeSource.ContentChanged
    {
        add => ContentChanged += value;
        remove => ContentChanged -= value;
    }
    public TriangleSurfaceSession(Render3DViewportOptions? options = null)
    {
        _options = options ?? new();
    }

    /// <summary>Explicit background submission, requiring a platform background feature.
    /// Dispatcher must post to the owning UI thread. The default constructor stays synchronous.</summary>
    public TriangleSurfaceSession(Action<Action> dispatchToOwner,Render3DViewportOptions? options=null):this(options)
    { _dispatch=dispatchToOwner??throw new ArgumentNullException(nameof(dispatchToOwner)); }

    /// <summary>Explicit transport selection. CopiedFrame uses a bounded snapshot
    /// transfer, never claims same-device sharing and never blocks the owner on resize.</summary>
    public TriangleSurfaceSession(Action<Action> dispatchToOwner, GpuTriangleBackgroundTransport transport,
        Render3DViewportOptions? options = null) : this(dispatchToOwner, options)
    {
        if (transport != GpuTriangleBackgroundTransport.SameDevice && transport != GpuTriangleBackgroundTransport.CopiedFrame)
            throw new ArgumentOutOfRangeException(nameof(transport));
        _transport = transport;
    }

    public Camera3D Camera
    {
        get => _camera;
        set
        {
            Check();
            _camera = value ?? throw new ArgumentNullException(nameof(value));
            Invalidate();
        }
    }

    public IRender3DContent? Content
    {
        get => _content;
        set
        {
            Check();
            if (value is not Scene3DGraph) _ = Render3DContent.GetBatches(value);
            if (_content is Scene3DGraph oldGraph) oldGraph.Changed -= OnSceneGraphChanged;
            _content = value;
            if (_content is Scene3DGraph newGraph) newGraph.Changed += OnSceneGraphChanged;
            Invalidate();
        }
    }

    private void OnSceneGraphChanged(object? sender, EventArgs e)
    {
        if (_disposed) return;
        Invalidate();
    }

    private void Check(bool drain = true)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(TriangleSurfaceSession));
        if (_thread != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Use the device thread.");
        DrainReaderReturns(drain);
    }

    private void CancelRetry()
    {
        _waitingForReader = _deferred = false;
        _retry = null;
    }

    private void DispatchReaderReturn(Action action)
    {
        // Publish before posting. Even if a dispatcher shuts down or runs the
        // callback on a worker, the next owner operation can finish the return.
        _readerReturns.Enqueue(action);
        try
        {
            if (_ownerContext is { } context) context.Post(_ => DrainReaderReturns(), null);
            else RenderSurfaceController.TryRunAfterNativeFrame(() => DrainReaderReturns());
        }
        catch (InvalidOperationException) { /* The owner will drain on next access. */ }
    }

    private void DrainReaderReturns(bool notify = true)
    {
        if (Environment.CurrentManagedThreadId != _thread || _returningReaders) return;
        if (!_readerReturns.IsEmpty)
        {
            _returningReaders = true;
            try
            {
                while (_readerReturns.TryDequeue(out var action)) action();
            }
            finally { _returningReaders = false; }
        }
        // The posted drain (or next headless owner operation) is already a
        // separate turn. Notify only after all EndRead callbacks have returned.
        if (notify && _deferred) _retry?.Invoke();
    }

    private void ReadersDrained(object? sender, EventArgs args)
    {
        if (Environment.CurrentManagedThreadId != _thread)
        {
            DispatchReaderReturn(() => ReadersDrained(sender, args));
            return;
        }
        if (sender is not IGpuSurfaceLease lease || !_slots.Contains(lease)) return;
        if (!_waitingForReader || (_slots.Count > 1 && ReferenceEquals(sender, _ready))) return;
        _waitingForReader = false;
        if (_retry != null) return;
        void Request()
        {
            if (Environment.CurrentManagedThreadId != _thread || _retry != (Action)Request) return;
            CancelRetry();
            if (_dirty && !_disposed) FrameRequested?.Invoke(this, EventArgs.Empty);
        }
        _retry = Request;
        if (_returningReaders)
        {
            _deferred = true;
            return;
        }
        try
        {
            if (_ownerContext != null) _ownerContext.Post(_ => Request(), null);
            else _deferred = !RenderSurfaceController.TryRunAfterNativeFrame(Request);
        }
        catch (InvalidOperationException) { _deferred = true; }
    }

    private void Invalidate()
    {
        CancelRetry();
        _version++;
        _dirty = true;
        ContentChanged?.Invoke(this, EventArgs.Empty);
        FrameRequested?.Invoke(this, EventArgs.Empty);
    }

    public void Attach(IRenderSurfaceGpuFeature device)
    {
        Check();
        if (_device is not null)
            throw new InvalidOperationException("Already attached.");
        _lastTransferStatus = null; Diagnostics.TriangleTransfer = null;
        var triangles = device as IGpuTriangleSurfaceFeature ?? throw new NotSupportedException("This GPU 2D host has no same-queue triangle target feature.");
        if(_dispatch is not null)
        {
            if (_transport == GpuTriangleBackgroundTransport.CopiedFrame)
            {
                _transfer = device as IGpuTriangleTransferSurfaceFeature ?? throw new NotSupportedException("This host has no explicit copied-frame triangle transport.");
                _transferControl = device as IGpuTriangleTransferControlFeature;
                if (_transferControl is not null)
                {
                    _transferControl.IsTransferProfilingEnabled = _profileTransfer;
                    _transferEpoch = _transferControl.TriangleTransferStatus.Epoch;
                }
                _transfer.BackgroundCapacityAvailable += Capacity;
            }
            else
            {
                _background=device as IGpuBackgroundTriangleSurfaceFeature ?? throw new NotSupportedException("This host has no explicit same-device background transport.");
                _background.BackgroundCapacityAvailable+=Capacity;
            }
        }
        _ownerContext = SynchronizationContext.Current;
        if (_ownerContext?.GetType() == typeof(SynchronizationContext)) _ownerContext = null;
        _device=triangles;
        Capabilities = new(_device.TriangleBackend, true, true, true);
        Diagnostics.DeviceDescription = _device.TriangleBackend;
        Diagnostics.MeshUploads = (_device as IGpuMeshDiagnosticsFeature)?.MeshDiagnostics;
    }

    public void Resize(RenderSurfaceInfo info)
    {
        Check();
        if (_device is null)
            throw new InvalidOperationException("Attach before Resize.");
        var transient = _device as IGpuTransientDepthFeature;
        bool memoryless = transient?.UsesMemorylessDepth == true;
        int pixelBytes = memoryless ? 4 : 8;
        long? singleBudget = memoryless && _dispatch is null ? transient!.SingleTargetBudgetBytes : null;
        var fit = _options.Resolve(info, Diagnostics, out var slots,
            _device as IGpuTriangleSurfaceLimitsFeature, pixelBytes, singleBudget);
        if (_info is { } old && old.Generation == fit.Generation && old.PixelWidth == fit.PixelWidth && old.PixelHeight == fit.PixelHeight && _slots.Count == slots && _slots.All(s => s.IsValid))
        {
            if (old.LogicalSize != fit.LogicalSize)
            {
                _version++;
                _dirty = true;
            }

            _info = fit;
            return;
        }

        Clear();
        _info = fit;
        if (fit.PixelWidth == 0 || fit.PixelHeight == 0)
            return;
        try
        {
            for (var i = 0; i < slots; i++)
            {
                var lease = _device.CreateGpuSurface(fit.PixelWidth, fit.PixelHeight);
                _slots.Add(lease);
                if (_dispatch is null && lease is IGpuReaderNotifications notifications)
                {
                    notifications.DispatchReadEnd = DispatchReaderReturn;
                    notifications.ReadersDrained += ReadersDrained;
                }
                Diagnostics.AllocatedBytes += checked((long)fit.PixelWidth * fit.PixelHeight * pixelBytes);
            }
        }
        catch (NotSupportedException) when (memoryless && !transient!.UsesMemorylessDepth)
        {
            Clear();
            _info = null;
            Resize(info);
        }
        catch
        {
            Clear();
            throw;
        }

        _dirty = true;
    }

    public IGpuSurfaceLease? Render(RenderFrame frame)
    {
        Check();
        if (_device is null || _info is not { } info)
            throw new InvalidOperationException("Attach and Resize first.");
        if (info.PixelWidth == 0 || info.PixelHeight == 0 || info.LogicalSize.Width <= 0 || info.LogicalSize.Height <= 0)
            return null;
        if (_transferControl is not null)
        {
            _lastTransferStatus = _transferControl.TriangleTransferStatus;
            Diagnostics.TriangleTransfer = _transferControl.TriangleTransferDiagnostics;
            if (_transferEpoch != _lastTransferStatus.Epoch)
            {
                _transferEpoch = _lastTransferStatus.Epoch;
                Clear(); _info = null; Resize(info);
            }
        }
        if((_background?.BackgroundRenderError ?? _transfer?.BackgroundRenderError) is { } error)throw new InvalidOperationException("Background GPU submission failed.",error);
        if (_slots.Any(s => !s.IsValid))
            Resize(info);
        if(_pending is { } pending)
        {
            if(!pending.Task.IsCompleted)return _ready;
            bool dispatchFailed;
            lock(pending.Gate)
            {
                dispatchFailed=pending.DispatchFailed;
                if(!dispatchFailed)
                {
                    if(pending.Claimed)throw new InvalidOperationException("Background submission already released.");
                    pending.Claimed=true;
                }
            }
            Volatile.Write(ref _pending,null);
            if(dispatchFailed)
            {
                pending.Writing.Dispose();
                _dirty=true;
            }
            else
            {
                try
                {
                    using var submitted=pending.Task.GetAwaiter().GetResult();submitted.Complete(pending.Writing);pending.Writing.Publish();
                    Diagnostics.MeshUploads=submitted.MeshDiagnostics;_ready=pending.Lease;_dirty=_version!=pending.Version;
                    Diagnostics.SubmittedFrames++;Diagnostics.LastSubmitDuration=TimeSpan.FromSeconds((double)(System.Diagnostics.Stopwatch.GetTimestamp()-pending.Began)/System.Diagnostics.Stopwatch.Frequency);
                }
                finally{pending.Writing.Dispose();}
            }
        }
        if (!_dirty && _ready?.IsValid == true)
            return _ready;
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        var version = _version;
        foreach (var slot in _slots)
        {
            if ((_slots.Count > 1 && ReferenceEquals(slot, _ready)) || !slot.TryBeginWrite(out var writing))
                continue;
            if(_background is not null || _transfer is not null)
            {
                try
                {
                    var bgScene = _background as IGpuBackgroundScene3DSurfaceFeature;
                    var transferScene = _transfer as IGpuScene3DTransferSurfaceFeature;
                    Task<IGpuTriangleSubmission>? task;
                    bool accepted;
                    if (bgScene is not null)
                    {
                        Render3DContent.ResolveSceneSubmission(_content, _camera, (float)(info.LogicalSize.Width / info.LogicalSize.Height), supportsSceneSubmission: true, out var bgSceneSubmission, out var submitBatches, out var projection, out var compiledBg);
                        Diagnostics.SceneCompile = compiledBg?.Diagnostics;
                        accepted = bgSceneSubmission is not null
                            ? bgScene.TryRecordScene(writing!, bgSceneSubmission, _options.TransparentBackground, out task)
                            : bgScene.TryRecordTriangles(writing!, submitBatches, projection, _options.TransparentBackground, out task);
                    }
                    else if (transferScene is not null)
                    {
                        Render3DContent.ResolveSceneSubmission(_content, _camera, (float)(info.LogicalSize.Width / info.LogicalSize.Height), supportsSceneSubmission: true, out var transferSceneSubmission, out var submitBatches, out var projection, out var compiledBg);
                        Diagnostics.SceneCompile = compiledBg?.Diagnostics;
                        accepted = transferSceneSubmission is not null
                            ? transferScene.TryRecordScene(writing!, transferSceneSubmission, _options.TransparentBackground, out task)
                            : transferScene.TryRecordTriangles(writing!, submitBatches, projection, _options.TransparentBackground, out task);
                    }
                    else
                    {
                        Render3DContent.ResolveSubmission(_content, _camera, (float)(info.LogicalSize.Width / info.LogicalSize.Height), out var submitBatches, out var projection, out var compiledBg);
                        Diagnostics.SceneCompile = compiledBg?.Diagnostics;
                        accepted = _background is not null
                            ? _background.TryRecordTriangles(writing!, submitBatches, projection, _options.TransparentBackground, out task)
                            : _transfer!.TryRecordTriangles(writing!, submitBatches, projection, _options.TransparentBackground, out task);
                    }
                    if(!accepted)
                    { writing!.Dispose();Diagnostics.SkippedBusyFrames++;return _ready; }
                    if (_transferControl is not null) _transferEpoch = _transferControl.TriangleTransferStatus.Epoch;
                    var queued=new Pending(task!,writing!,slot,version,start);Volatile.Write(ref _pending,queued);
                    _=task!.ContinueWith(_=>Completed(queued),TaskScheduler.Default);return _ready;
                }
                catch{writing!.Dispose();throw;}
            }
            CancelRetry();
            using (writing)
            {
                var sceneFeature = _device as IGpuScene3DSurfaceFeature;
                Render3DContent.ResolveSceneSubmission(
                    _content, _camera, (float)(info.LogicalSize.Width / info.LogicalSize.Height),
                    sceneFeature is not null,
                    out var sceneSubmission, out var submitBatches, out var projection, out var compiled);
                Diagnostics.SceneCompile = compiled?.Diagnostics;
                if (sceneSubmission is not null && sceneFeature is not null)
                    sceneFeature.RenderScene(writing!, sceneSubmission, _options.TransparentBackground);
                else
                    _device.RenderTriangles(writing!, submitBatches, projection, _options.TransparentBackground);
                Diagnostics.MeshUploads = (_device as IGpuMeshDiagnosticsFeature)?.MeshDiagnostics;
                writing!.Publish();
            }

            _ready = slot;
            _dirty = _version != version;
            Diagnostics.SubmittedFrames++;
            Diagnostics.LastSubmitDuration = TimeSpan.FromSeconds((double)(System.Diagnostics.Stopwatch.GetTimestamp() - start) / System.Diagnostics.Stopwatch.Frequency);
            return slot;
        }

        if (_dispatch is null && _dirty) _waitingForReader = true;
        Diagnostics.SkippedBusyFrames++;
        return _ready;
    }

    private void Capacity(object? sender,EventArgs args)
    {
        try{_dispatch!(()=>{if(!_disposed&&(_background is not null || _transfer is not null)&&(_dirty||(_background?.BackgroundRenderError ?? _transfer?.BackgroundRenderError) is not null))FrameRequested?.Invoke(this,EventArgs.Empty);});}
        catch { /* The owner dispatcher may already be closed. */ }
    }
    private void Completed(Pending pending)
    {
        if(!ReferenceEquals(Volatile.Read(ref _pending),pending))
        {
            if (_transport == GpuTriangleBackgroundTransport.CopiedFrame)
            { try { _dispatch!(() => ReleaseResult(pending)); } catch { ReleaseResult(pending); } }
            else ReleaseResult(pending);
            return;
        }
        try{_dispatch!(()=>{if(!ReferenceEquals(_pending,pending)){ReleaseResult(pending);return;}Check();FrameRequested?.Invoke(this,EventArgs.Empty);});}
        catch{ReleaseResult(pending, dispatchFailed: true);}
    }
    private static void ReleaseResult(Pending pending, bool dispatchFailed = false)
    {
        lock(pending.Gate)
        {
            if(dispatchFailed)pending.DispatchFailed=true;
            if(pending.Claimed)return;
            if(pending.Task.Status==TaskStatus.RanToCompletion){pending.Claimed=true;pending.Task.Result.Dispose();}
            else if(pending.Task.IsFaulted){pending.Claimed=true;_=pending.Task.Exception;}
        }
    }
    private void Clear()
    {
        CancelRetry();
        Exception? failure = null;
        var pending=Interlocked.Exchange(ref _pending,null);
        if(pending is not null)
        {
            if (_transport == GpuTriangleBackgroundTransport.CopiedFrame || _background is IGpuIndependentBackgroundProducerFeature)
            {
                // Independent workers never access this output. Cancel it without
                // waiting for recording; Completed retires their late result.
                // Browser promises likewise require the owner event loop.
                if (pending.Task.IsCompleted)
                {
                    try { ReleaseResult(pending); } catch (Exception error) { failure = error; }
                }
            }
            else
            lock(pending.Gate)
            {
                if(!pending.Claimed)
                {
                    pending.Claimed=true;
                    // Resize/detach drain only bounded CPU encoding/submission. No GPU
                    // fence polling/wait: native command buffers retain queued resources.
                    try
                    {
                        if (_background is IGpuBackgroundTriangleDrainFeature coordinated)
                            coordinated.DrainBackgroundTriangles(pending.Task);
                        pending.Task.GetAwaiter().GetResult().Dispose();
                    }
                    catch(Exception error){failure=error;}
                }
            }
            try{pending.Writing.Dispose();}catch(Exception error){failure??=error;}
        }
        foreach (var lease in _slots)
        {
            try
            {
                if (lease is IGpuReaderNotifications notifications)
                {
                    notifications.ReadersDrained -= ReadersDrained;
                    notifications.DispatchReadEnd = null;
                }
                lease.Dispose();
            }
            catch (Exception error)
            {
                failure ??= error;
            }
        }

        _slots.Clear();
        _ready = null;
        Diagnostics.AllocatedBytes = 0;
        if (failure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    public void Detach()
    {
        Check(false);
        try
        {
            Clear();
        }
        finally
        {
            try
            {
                if (_transferControl is not null)
                {
                    _lastTransferStatus = _transferControl.TriangleTransferStatus;
                    Diagnostics.TriangleTransfer = _transferControl.TriangleTransferDiagnostics;
                }
            }
            catch (ObjectDisposedException) { /* The host may already have retired its JS proxies. */ }
            finally
            {
                if(_background is not null)_background.BackgroundCapacityAvailable-=Capacity;
                if(_transfer is not null)_transfer.BackgroundCapacityAvailable-=Capacity;
                _background=null;
                _transfer=null;
                _transferControl=null;
                _device = null;
                _info = null;
                _dirty = true;
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        Check(false);
        try
        {
            Detach();
        }
        finally
        {
            if (_content is Scene3DGraph graph) graph.Changed -= OnSceneGraphChanged;
            _disposed = true;
            ContentChanged = null;
            FrameRequested = null;
        }
    }
}
