using System.Diagnostics;
using System.Numerics;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;

namespace MicroSugar.Mxui.Rendering.ThreeD.Direct3D11;

/// <summary>Optional 3D texture producer on an explicitly supplied graphics device. Does not
/// create a device, own presentation, copy software pixels or affect default 2D rendering.</summary>
public sealed class Direct3D11Session : IRender3DSession, IRender3DDeviceFailureSource, IRenderSurfaceContentChangeSource
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly Render3DViewportOptions _options;
    private readonly List<(IGpuSurfaceLease Lease, Direct3D11Cube.Target Target)> _slots = new();
    private readonly Action<Action>? _dispatch;
    private Direct3D11BackgroundRenderer? _background;
    private Pending? _pending;
    private sealed record Pending(Task<Direct3D11BackgroundRenderer.Commands> Task,
        GpuSurfaceWriteFrame Writing, IGpuSurfaceLease Lease, int Next, long Version, long Began)
    { internal readonly object Gate = new(); internal bool Claimed; internal bool DispatchFailed; }
    private Direct3D11Device? _device;
    private Direct3D11Cube? _pipeline;
    private RenderSurfaceInfo? _info;
    private IGpuSurfaceLease? _ready;
    private bool _dirty = true, _disposed;
    private int _next;
    private long _version;
    private Camera3D _camera = Camera3D.Default;
    private IRender3DContent? _content = new Cube3DContent();
    public Render3DCapabilities Capabilities { get; } = new("D3D11 / shared-device texture", true, true, true);
    public Render3DFrameDiagnostics Diagnostics { get; } = new();
    public event EventHandler? FrameRequested;
    private event EventHandler? ContentChanged;
    event EventHandler? IRenderSurfaceContentChangeSource.ContentChanged
    {
        add => ContentChanged += value;
        remove => ContentChanged -= value;
    }
    public Direct3D11Session(Render3DViewportOptions? options = null) { _options = options ?? new(); }
    /// <param name="options">Output dimensions and allocation budget.</param>
    /// <param name="dispatchToOwner">Optional explicit background recording. Must post
    /// callbacks to the owning UI thread; null retains synchronous same-queue rendering.</param>
    public Direct3D11Session(Action<Action> dispatchToOwner, Render3DViewportOptions? options = null)
    { _options = options ?? new(); _dispatch = dispatchToOwner ?? throw new ArgumentNullException(nameof(dispatchToOwner)); }
    public Camera3D Camera { get => _camera; set { Check(); _camera = value ?? throw new ArgumentNullException(nameof(value)); Invalidate(); } }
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
    private void OnSceneGraphChanged(object? sender, EventArgs e) { if (!_disposed) Invalidate(); }
    private void Check()
    { if (_disposed) throw new ObjectDisposedException(nameof(Direct3D11Session)); if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Use the graphics UI thread."); }
    private void Invalidate() { _version++; _dirty = true; ContentChanged?.Invoke(this, EventArgs.Empty); FrameRequested?.Invoke(this, EventArgs.Empty); }
    public bool IsDeviceLost(Exception error)
    {
        if (error is AggregateException aggregate) return aggregate.Flatten().InnerExceptions.Any(IsDeviceLost);
        return unchecked((uint)error.HResult) is 0x887A0005 or 0x887A0006 or 0x887A0007 or 0x887A0020 or 0x8899000C;
    }
    public void Attach(IRenderSurfaceGpuFeature device)
    {
        Check(); if (_device is not null) throw new InvalidOperationException("Already attached.");
        var resolved = device switch
        {
            Direct3D11Device direct => direct,
            IRenderSurfaceGraphicsDeviceFeature shared when shared.GraphicsDevice is Direct3D11Device direct => direct,
            _ => throw new NotSupportedException("Select the explicit shared D3D11 device adapter.")
        };
        resolved.Check(); _device = resolved;
        try { if (_dispatch is not null) _background = new(resolved); }
        catch { _device = null; throw; }
        _dirty = true;
    }
    public void Resize(RenderSurfaceInfo info)
    {
        Check(); if (_device is null) throw new InvalidOperationException("Attach before Resize.");
        var fit = _options.Resolve(info, Diagnostics, out var slots);
        if (_slots.Count != 0 && _info is { } old && old.PixelWidth == fit.PixelWidth && old.PixelHeight == fit.PixelHeight &&
            old.Generation == fit.Generation && _slots.All(s => s.Lease.IsValid))
        {
            if (old.LogicalSize != fit.LogicalSize) { _version++; _dirty = true; }
            _info = fit; return;
        }
        Clear(false); _info = fit;
        if (_background is not null && _background.Identity.Generation != _device.Identity.Generation)
        { _background.Dispose(); _background = new(_device); }
        if (fit.PixelWidth == 0 || fit.PixelHeight == 0 || fit.LogicalSize.Width == 0 || fit.LogicalSize.Height == 0) return;
        try
        {
            _pipeline ??= new(_device); Diagnostics.MeshUploads = _pipeline.MeshDiagnostics; Diagnostics.DeviceDescription = _pipeline.DeviceDescription; Diagnostics.HardwareAccelerated = _pipeline.HardwareAccelerated;
            for (var i = 0; i < slots; i++)
            {
                var lease = _device.CreateGpuSurface(fit.PixelWidth, fit.PixelHeight);
                try
                {
                    if (!lease.TryBeginWrite(out var writing)) throw new InvalidOperationException("New texture is unexpectedly busy.");
                    using (writing) _slots.Add((lease, _pipeline.CreateTarget(writing!)));
                    Diagnostics.AllocatedBytes += checked((long)fit.PixelWidth * fit.PixelHeight * 8); // color plus depth
                }
                catch { lease.Dispose(); throw; }
            }
            _dirty = true;
        }
        catch { Clear(); throw; }
    }
    public IGpuSurfaceLease? Render(RenderFrame frame)
    {
        Check(); if (_device is null || _info is null) throw new InvalidOperationException("Attach and Resize before Render.");
        if (_info.PixelWidth == 0 || _info.PixelHeight == 0 || _info.LogicalSize.Width <= 0 || _info.LogicalSize.Height <= 0) return null;
        if (_slots.Any(s => !s.Lease.IsValid)) Resize(_info);
        if (_pending is { } pending)
        {
            if (!pending.Task.IsCompleted) return _ready;
            bool dispatchFailed;
            lock (pending.Gate)
            {
                dispatchFailed = pending.DispatchFailed;
                if (!dispatchFailed)
                {
                    if (pending.Claimed) throw new InvalidOperationException("Recording completion already released.");
                    pending.Claimed = true;
                }
            }
            Volatile.Write(ref _pending, null);
            if (dispatchFailed)
            {
                pending.Writing.Dispose();
                _dirty = true;
            }
            else
            {
                try
                {
                    using var commands = pending.Task.GetAwaiter().GetResult();
                    commands.Execute(pending.Writing); pending.Writing.Publish(); Diagnostics.MeshUploads = commands.MeshDiagnostics;
                    _ready = pending.Lease; _next = pending.Next; _dirty = pending.Version != _version;
                    Diagnostics.SubmittedFrames++; Diagnostics.LastSubmitDuration = Stopwatch.GetElapsedTime(pending.Began);
                }
                finally { pending.Writing.Dispose(); }
            }
        }
        if (!_dirty && _ready?.IsValid == true) return _ready;
        var began = Stopwatch.GetTimestamp(); var version = _version;
        for (var offset = 0; offset < _slots.Count; offset++)
        {
            var index = (_next + offset) % _slots.Count; var slot = _slots[index];
            if (ReferenceEquals(slot.Lease, _ready) || !slot.Lease.TryBeginWrite(out var writing)) continue;
            if (_background is not null)
            {
                try
                {
                    Render3DContent.ResolveSceneSubmission(_content, _camera, (float)(_info.LogicalSize.Width / _info.LogicalSize.Height), supportsSceneSubmission: true, out var bgSceneSubmission, out var batches, out var vp, out var bgCompiled);
                    Diagnostics.SceneCompile = bgCompiled?.Diagnostics;
                    var accepted = bgSceneSubmission is not null
                        ? _background.TryRecordScene(writing!, bgSceneSubmission, _options.TransparentBackground, out var task)
                        : _background.TryRecord(writing!, batches, vp, _options.TransparentBackground, out task);
                    if (!accepted)
                    { writing!.Dispose(); Diagnostics.SkippedBusyFrames++; return _ready; }
                    var queued = new Pending(task!, writing!, slot.Lease, (index + 1) % _slots.Count, version, began);
                    Volatile.Write(ref _pending, queued);
                    _ = task!.ContinueWith(_ => Completed(queued), TaskScheduler.Default);
                    return _ready;
                }
                catch { writing!.Dispose(); throw; }
            }
            using (writing)
            {
                Render3DContent.ResolveSceneSubmission(_content, _camera, (float)(_info.LogicalSize.Width / _info.LogicalSize.Height), supportsSceneSubmission: true, out var sceneSubmission, out var batches, out var vp, out var compiled);
                if (compiled is not null && sceneSubmission is not null)
                {
                    Diagnostics.SceneCompile = compiled.Diagnostics;
                    _pipeline!.DrawScene(slot.Target, _info.PixelWidth, _info.PixelHeight, _options.TransparentBackground, sceneSubmission);
                }
                else
                {
                    Diagnostics.SceneCompile = compiled?.Diagnostics;
                    _pipeline!.Draw(slot.Target, vp, _info.PixelWidth, _info.PixelHeight, _options.TransparentBackground, batches);
                }
                writing!.Publish();
            }
            _ready = slot.Lease; _next = (index + 1) % _slots.Count; _dirty = version != _version;
            Diagnostics.SubmittedFrames++; Diagnostics.LastSubmitDuration = Stopwatch.GetElapsedTime(began); return _ready;
        }
        Diagnostics.SkippedBusyFrames++; return _ready;
    }
    private void Completed(Pending pending)
    {
        if (!ReferenceEquals(Volatile.Read(ref _pending), pending)) { ReleaseResult(pending); return; }
        try
        {
            _dispatch!(() =>
            {
                if (!ReferenceEquals(_pending, pending)) { ReleaseResult(pending); return; }
                Check(); FrameRequested?.Invoke(this, EventArgs.Empty);
            });
        }
        catch { ReleaseResult(pending, dispatchFailed: true); } // Dispatcher shutdown or unready handle: release commands safely and let UI thread retire Writing on next Render/Clear.
    }
    private static void ReleaseResult(Pending pending, bool dispatchFailed = false)
    {
        lock(pending.Gate)
        {
            if (dispatchFailed) pending.DispatchFailed = true;
            if(pending.Claimed)return;
            if (pending.Task.IsCompletedSuccessfully) { pending.Claimed = true; pending.Task.Result.Dispose(); }
            else if (pending.Task.IsFaulted) { pending.Claimed = true; _ = pending.Task.Exception; }
        }
    }
    private void Clear(bool releasePipeline = true)
    {
        var pending = Interlocked.Exchange(ref _pending, null);
        if (pending is not null) { pending.Writing.Dispose(); if (pending.Task.IsCompleted) ReleaseResult(pending); }
        foreach (var slot in _slots) { slot.Target.Dispose(); slot.Lease.Dispose(); }
        _slots.Clear();
        if (releasePipeline) { _pipeline?.Dispose(); _pipeline = null; }
        _ready = null; _next = 0; Diagnostics.AllocatedBytes = 0;
    }
    public void Detach() { Check(); try { Clear(); } finally { _background?.Dispose(); _background = null; _device = null; _info = null; _dirty = true; } }
    public void Dispose() { if (_disposed) return; Check(); try { Detach(); } finally { if (_content is Scene3DGraph graph) graph.Changed -= OnSceneGraphChanged; _disposed = true; ContentChanged = null; FrameRequested = null; } }
}
