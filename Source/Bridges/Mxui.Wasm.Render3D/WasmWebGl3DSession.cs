using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.ThreeD;

namespace MicroSugar.Mxui.Wasm.Rendering.ThreeD;

/// <summary>Optional same-context depth cube. No timer, readPixels, cross-canvas transfer,
/// per-frame target allocation, or third-party engine dependency.</summary>
public sealed partial class WasmWebGl3DSession : IRender3DSession, IRender3DDeviceFailureSource, IRenderSurfaceContentChangeSource
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly Render3DViewportOptions _options;
    private readonly List<IGpuSurfaceLease> _slots = new(3);
    private WasmWebGlSurfaceHost? _host;
    private JSObject? _pipeline;
    private Guid _deviceId;
    private RenderSurfaceInfo? _info;
    private IGpuSurfaceLease? _ready;
    private int _next;
    private bool _disposed, _dirty = true;
    private Camera3D _camera = Camera3D.Default;
    private IRender3DContent? _content = new Cube3DContent();
    public Render3DCapabilities Capabilities { get; private set; } = new("Wasm / same-context WebGL2 depth cube", true, true, true);
    public Render3DFrameDiagnostics Diagnostics { get; } = new();
    public event EventHandler? FrameRequested;
    private event EventHandler? ContentChanged;
    event EventHandler? IRenderSurfaceContentChangeSource.ContentChanged
    {
        add => ContentChanged += value;
        remove => ContentChanged -= value;
    }
    public WasmWebGl3DSession(Render3DViewportOptions? options = null) => _options = options ?? new();
    private void Check()
    {
        if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("WebGL session belongs to the browser device thread.");
        if (_disposed) throw new ObjectDisposedException(nameof(WasmWebGl3DSession));
    }
    public Camera3D Camera { get => _camera; set { Check(); _camera = value ?? throw new ArgumentNullException(nameof(value)); _version++; _dirty = true; ContentChanged?.Invoke(this, EventArgs.Empty); FrameRequested?.Invoke(this, EventArgs.Empty); } }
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
            _version++; _dirty = true; ContentChanged?.Invoke(this, EventArgs.Empty); FrameRequested?.Invoke(this, EventArgs.Empty);
        }
    }
    private void OnSceneGraphChanged(object? sender, EventArgs e)
    {
        if (_disposed) return;
        _version++; _dirty = true; ContentChanged?.Invoke(this, EventArgs.Empty); FrameRequested?.Invoke(this, EventArgs.Empty);
    }
    public bool IsDeviceLost(Exception error) => error is WebGlDeviceLostException ||
        error is AggregateException aggregate && aggregate.Flatten().InnerExceptions.Any(IsDeviceLost);
    public void Attach(IRenderSurfaceGpuFeature device)
    {
        Check(); if (_host is not null) throw new InvalidOperationException("Already attached.");
        _host = device as WasmWebGlSurfaceHost ?? throw new NotSupportedException("An explicit WasmWebGlSurfaceHost is required; Canvas2D is not a WebGL texture device.");
        Capabilities = new(_host.UsesWorker ? "Wasm / Worker-owned WebGL2" : "Wasm / same-context WebGL2 depth cube", true, true, true);
        _dirty = true;
    }
    public void Resize(RenderSurfaceInfo info)
    {
        Check(); var host = _host ?? throw new InvalidOperationException("Attach before Resize."); var fitted = _options.Resolve(info, Diagnostics, out var slots);
        if (_info is { } old && old.PixelWidth == fitted.PixelWidth && old.PixelHeight == fitted.PixelHeight && old.Generation == fitted.Generation &&
            old.ScaleX == fitted.ScaleX && old.ScaleY == fitted.ScaleY && _deviceId == host.DeviceId && _slots.All(slot => slot.IsValid)) return;
        var retainPipeline = _pipeline is not null && _deviceId == host.DeviceId && _info?.Generation == fitted.Generation;
        Clear(!retainPipeline); _info = fitted;
        if (fitted.PixelWidth == 0 || fitted.PixelHeight == 0 || fitted.LogicalSize.Width == 0 || fitted.LogicalSize.Height == 0) return;
        try
        {
            var device = host.Device; _deviceId = host.DeviceId;
            _pipeline ??= host.CreatePipeline();
            Diagnostics.DeviceDescription = device.GetPropertyAsString("renderer");
            // Browsers may mask adapter identity. Unknown is not promoted to hardware=true.
            Diagnostics.HardwareAccelerated = device.GetPropertyAsString("hardware") switch { "yes" => true, "no" => false, _ => null };
            for (var i = 0; i < slots; i++)
            {
                var lease = host.CreateGpuSurface(fitted.PixelWidth, fitted.PixelHeight);
                if (lease.Descriptor.DeviceId != _deviceId || lease.Descriptor.Generation != fitted.Generation)
                { lease.Dispose(); throw new NotSupportedException("Output generation/device does not match this WebGL context."); }
                _slots.Add(lease); Diagnostics.AllocatedBytes += checked((long)fitted.PixelWidth * fitted.PixelHeight * 8);
            }
            _dirty = true;
        }
        catch (Exception error)
        {
            var cause = error is JSException && host.IsDeviceLost ? new WebGlDeviceLostException(error) : error;
            DrawingSessionCleanup.Rollback(cause, () => Clear()); throw;
        }
    }
    public IGpuSurfaceLease? Render(RenderFrame frame)
    {
        Check(); var host = _host ?? throw new InvalidOperationException("Attach before Render.");
        var info = _info ?? throw new InvalidOperationException("Resize before Render.");
        if (info.PixelWidth == 0 || info.PixelHeight == 0 || info.LogicalSize.Width == 0 || info.LogicalSize.Height == 0) return null;
        if (_deviceId != host.DeviceId || _slots.Any(slot => !slot.IsValid)) Resize(info);
        if (host.UsesWorker) return RenderWorker(host, info);
        if (!_dirty && _ready?.IsValid == true) return _ready;
        var began = Stopwatch.GetTimestamp();
        for (var offset = 0; offset < _slots.Count; offset++)
        {
            var index = (_next + offset) % _slots.Count; var slot = _slots[index];
            if (ReferenceEquals(slot, _ready) || !slot.TryBeginWrite(out var write)) continue;
            using (write)
            {
                var target = write!.GetResource<WasmWebGlSurfaceResource>();
                try
                {
                    Render3DContent.ResolveSceneSubmission(_content, _camera, (float)(info.LogicalSize.Width / info.LogicalSize.Height), supportsSceneSubmission: true, out var sceneSubmission, out var batches, out var vp, out var compiled);
                    Diagnostics.SceneCompile = compiled?.Diagnostics;
                    if (sceneSubmission is not null)
                        WebGlInterop.DrawScene(_pipeline!, target.Target, GpuScene3DBinaryPacket.Serialize(sceneSubmission, _options.TransparentBackground), _options.TransparentBackground);
                    else
                        WebGlInterop.DrawMeshes(_pipeline!, target.Target, GpuTrianglePacket.Serialize(batches, vp), _options.TransparentBackground);
                }
                catch (JSException error) when (host.IsDeviceLost) { throw new WebGlDeviceLostException(error); }
                using (var s = WebGlInterop.GetMeshDiagnostics(_pipeline!)) Diagnostics.MeshUploads = new(
            (long)s.GetPropertyAsDouble("geometryUploads"), (long)s.GetPropertyAsDouble("textureUploads"),
            (long)s.GetPropertyAsDouble("uploadedBytes"), (long)s.GetPropertyAsDouble("cacheHits"),
            (long)s.GetPropertyAsDouble("evictions"), (long)s.GetPropertyAsDouble("residentBytes"),
            (int)s.GetPropertyAsDouble("residentResources"), s.GetPropertyAsDouble("lastDecodeMs"),
            s.GetPropertyAsDouble("lastUploadMs"), s.GetPropertyAsDouble("lastEncodeMs"));
                write.Publish();
            }
            _ready = slot; _next = (index + 1) % _slots.Count; _dirty = false; Diagnostics.SubmittedFrames++;
            Diagnostics.LastSubmitDuration = TimeSpan.FromSeconds((double)(Stopwatch.GetTimestamp() - began) / Stopwatch.Frequency);
            return _ready;
        }
        Diagnostics.SkippedBusyFrames++; return _ready;
    }
    public void Detach() { Check(); try { Clear(); } finally { _host = null; _info = null; } }
    private void Clear(bool releasePipeline = true)
    {
        _epoch++; _pendingWorker = false; _workerError = null;
        _ready = null; _next = 0; _dirty = true;
        var pipeline = releasePipeline ? _pipeline : null; if (releasePipeline) { _pipeline = null; Diagnostics.MeshUploads = new(); }
        DrawingSessionCleanup.Run(
            // The RPC draw was enqueued synchronously before returning to UI.
            // Release/retire commands follow it on that SAME worker channel.
            // Cancel CPU write scopes now; stale replies cannot publish, and
            // rapid resize need not keep old targets inside the UI pool budget.
            () => DrawingSessionCleanup.DisposeAll(_workerWrites.ToArray()),
            () => _workerWrites.Clear(),
            () => DrawingSessionCleanup.DisposeAll(_slots),
            () => { _slots.Clear(); Diagnostics.AllocatedBytes = 0; },
            () => { if (pipeline is not null) _host!.DisposePipeline(pipeline); },
            () => pipeline?.Dispose());
    }
    public void Dispose() { if (_disposed) return; Check(); try { Detach(); } finally { if (_content is Scene3DGraph graph) graph.Changed -= OnSceneGraphChanged; _disposed = true; ContentChanged = null; FrameRequested = null; } }
}