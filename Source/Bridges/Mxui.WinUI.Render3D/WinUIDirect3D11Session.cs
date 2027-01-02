using System.Diagnostics;
using Microsoft.Graphics.Canvas;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.Rendering.ThreeD.Direct3D11;
namespace MicroSugar.Mxui.WinUI.Rendering.ThreeD;

/// <summary>Optional depth-tested cube on the actual Win2D D3D11 device. One ordered immediate queue,
/// no CPU readback, no frame timer, no per-frame shaders/buffers/targets, no extra presentation host.</summary>
public sealed class WinUIDirect3D11Session : IRender3DSession, IRender3DDeviceFailureSource, IRenderSurfaceContentChangeSource
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly Render3DViewportOptions _options;
    private readonly List<Slot> _slots = new();
    private IRenderSurfaceGpuFeature? _device;
    private Guid _deviceId;
    private WinUIDirect3D11Interop? _pipeline;
    private RenderSurfaceInfo? _info;
    private readonly Action<Action>? _dispatch;
    private long _version;
    private Pending? _pending;
    private sealed record Pending(Task<Direct3D11BackgroundRenderer.Commands> Task,GpuSurfaceWriteFrame Writing,
        IGpuSurfaceLease Lease,int Next,long Version,long Began)
    { internal readonly object Gate=new();internal bool Claimed;internal bool DispatchFailed; }
    private int _next;
    private IGpuSurfaceLease? _ready;
    private bool _dirty = true, _disposed;
    private Camera3D _camera = Camera3D.Default;
    private IRender3DContent? _content = new Cube3DContent();
    public Render3DCapabilities Capabilities { get; } = new("WinUI / same-device Direct3D11 depth cube", true, true, true);
    public Render3DFrameDiagnostics Diagnostics { get; } = new();
    public event EventHandler? FrameRequested;
    private event EventHandler? ContentChanged;
    event EventHandler? IRenderSurfaceContentChangeSource.ContentChanged
    {
        add => ContentChanged += value;
        remove => ContentChanged -= value;
    }
    public bool IsDeviceLost(Exception error)
    {
        if (error is AggregateException aggregate) return aggregate.Flatten().InnerExceptions.Any(IsDeviceLost);
        return unchecked((uint)error.HResult) is 0x887A0005 or 0x887A0006 or 0x887A0007 or 0x887A0020 or 0x8899000C;
    }
    public WinUIDirect3D11Session(Render3DViewportOptions? options = null) => _options = options ?? new();
    /// <summary>Explicit background recording on the actual Win2D device. Dispatcher
    /// posts callbacks to the owning surface thread; the default path stays synchronous.</summary>
    public WinUIDirect3D11Session(Action<Action> dispatchToOwner,Render3DViewportOptions? options=null):this(options)
    { _dispatch=dispatchToOwner??throw new ArgumentNullException(nameof(dispatchToOwner)); }
    private void Check() { if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("3D session belongs to its surface UI/device thread."); if (_disposed) throw new ObjectDisposedException(nameof(WinUIDirect3D11Session)); }
    public Camera3D Camera { get => _camera; set { Check(); _camera = value ?? throw new ArgumentNullException(nameof(value)); _version++; _dirty = true; ContentChanged?.Invoke(this, EventArgs.Empty); FrameRequested?.Invoke(this, EventArgs.Empty); } }
    public IRender3DContent? Content
    {
        get => _content; set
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
    public void Attach(IRenderSurfaceGpuFeature device)
    {
        Check(); if (_device is not null) throw new InvalidOperationException("Already attached."); if (device is null) throw new ArgumentNullException(nameof(device));
        if (device.GpuBackend != GpuBackend.Direct3D) throw new NotSupportedException("A same-device Win2D Direct3D surface is required."); _device = device; _dirty = true;
    }
    public void Resize(RenderSurfaceInfo info)
    {
        Check(); if (_device is null) throw new InvalidOperationException("Attach before Resize.");
        var fitted = _options.Resolve(info, Diagnostics, out var slots);
        if (_info is { } old && old.PixelWidth == fitted.PixelWidth && old.PixelHeight == fitted.PixelHeight && old.Generation == fitted.Generation &&
            old.ScaleX == fitted.ScaleX && old.ScaleY == fitted.ScaleY && _deviceId == _device.DeviceId && _slots.All(s => s.Lease.IsValid)) return;
        var retainPipeline = _pipeline is not null && _deviceId == _device.DeviceId && _info?.Generation == fitted.Generation;
        Clear(!retainPipeline); _info = fitted;
        if (fitted.PixelWidth == 0 || fitted.PixelHeight == 0 || fitted.LogicalSize.Width == 0 || fitted.LogicalSize.Height == 0) return;
        try
        {
            _deviceId = _device.DeviceId;
            for (var i = 0; i < slots; i++)
            {
                var lease = _device.CreateGpuSurface(fitted.PixelWidth, fitted.PixelHeight);
                try
                {
                    var desc = lease.Descriptor;
                    if (desc.DeviceId != _deviceId || desc.Format != GpuPixelFormat.Bgra8 || desc.AlphaMode != GpuAlphaMode.Premultiplied ||
                        desc.ColorSpace != GpuColorSpace.Srgb || desc.Origin != GpuSurfaceOrigin.TopLeft)
                        throw new NotSupportedException("Output must be same-device top-left BGRA premultiplied sRGB.");
                    if (!lease.TryBeginWrite(out var writing)) throw new InvalidOperationException("New target is unexpectedly busy.");
                    using (writing)
                    {
                        var target = writing!.GetResource<CanvasRenderTarget>();
                        _pipeline ??= new WinUIDirect3D11Interop(target,_dispatch is not null);
                        Diagnostics.MeshUploads = _pipeline.MeshDiagnostics; Diagnostics.DeviceDescription = _pipeline.DeviceDescription; Diagnostics.HardwareAccelerated = _pipeline.HardwareAccelerated;
                        _slots.Add(new Slot(lease, _pipeline.CreateTarget(target, fitted.PixelWidth, fitted.PixelHeight)));
                    }
                    Diagnostics.AllocatedBytes += checked((long)fitted.PixelWidth * fitted.PixelHeight * 8);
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
        if (_info.PixelWidth == 0 || _info.PixelHeight == 0 || _info.LogicalSize.Width == 0 || _info.LogicalSize.Height == 0) return null;
        if (_deviceId != _device.DeviceId || _slots.Any(s => !s.Lease.IsValid)) Resize(_info);
        if(_pending is { } pending)
        {
            if(!pending.Task.IsCompleted)return _ready;
            bool dispatchFailed;
            lock(pending.Gate)
            {
                dispatchFailed=pending.DispatchFailed;
                if(!dispatchFailed)
                {
                    if(pending.Claimed)throw new InvalidOperationException("Recording already released.");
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
                    using var commands=pending.Task.GetAwaiter().GetResult();
                    _pipeline!.Execute(pending.Writing.GetResource<CanvasRenderTarget>(),commands);pending.Writing.Publish();
                    Diagnostics.MeshUploads=commands.MeshDiagnostics;_ready=pending.Lease;_next=pending.Next;_dirty=_version!=pending.Version;
                    Diagnostics.SubmittedFrames++;Diagnostics.LastSubmitDuration=Stopwatch.GetElapsedTime(pending.Began);
                }
                finally{pending.Writing.Dispose();}
            }
        }
        if (!_dirty && _ready?.IsValid == true) return _ready;
        var began = Stopwatch.GetTimestamp();
        for (var offset = 0; offset < _slots.Count; offset++)
        {
            var index = (_next + offset) % _slots.Count; var slot = _slots[index];
            // Never overwrite the last ready image on an aborted draw.
            if (ReferenceEquals(slot.Lease, _ready)) continue;
            if (!slot.Lease.TryBeginWrite(out var write)) continue;
            if(_dispatch is not null)
            {
                try
                {
                    Render3DContent.ResolveSceneSubmission(_content, _camera, (float)(_info.LogicalSize.Width / _info.LogicalSize.Height), supportsSceneSubmission: true, out var bgSceneSubmission, out var batches, out var vp, out var bgCompiled);
                    Diagnostics.SceneCompile = bgCompiled?.Diagnostics;
                    var accepted = bgSceneSubmission is not null
                        ? _pipeline!.TryRecordScene(write!.GetResource<CanvasRenderTarget>(), bgSceneSubmission, _options.TransparentBackground, out var task)
                        : _pipeline!.TryRecord(write!.GetResource<CanvasRenderTarget>(), batches, vp, _options.TransparentBackground, out task);
                    if(!accepted)
                    {write!.Dispose();Diagnostics.SkippedBusyFrames++;return _ready;}
                    var queued=new Pending(task!,write!,slot.Lease,(index+1)%_slots.Count,_version,began);Volatile.Write(ref _pending,queued);
                    _=task!.ContinueWith(_=>Completed(queued),TaskScheduler.Default);return _ready;
                }
                catch{write!.Dispose();throw;}
            }
            using (write)
            {
                // Projection and picking share logical aspect; physical DPI can be anisotropic.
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
                write!.Publish();
            }
            _ready = slot.Lease; _next = (index + 1) % _slots.Count; _dirty = false; Diagnostics.SubmittedFrames++;
            Diagnostics.LastSubmitDuration = TimeSpan.FromSeconds((double)(Stopwatch.GetTimestamp() - began) / Stopwatch.Frequency);
            return _ready;
        }
        Diagnostics.SkippedBusyFrames++; return _ready;
    }
    public void Detach() { Check(); try { Clear(); } finally { _device = null; _info = null; } }
    private void Completed(Pending pending)
    {
        if(!ReferenceEquals(Volatile.Read(ref _pending),pending)){ReleaseResult(pending);return;}
        try{_dispatch!(()=>{if(!ReferenceEquals(_pending,pending)){ReleaseResult(pending);return;}Check();FrameRequested?.Invoke(this,EventArgs.Empty);});}
        catch{ReleaseResult(pending, dispatchFailed: true);}
    }
    private static void ReleaseResult(Pending pending, bool dispatchFailed = false)
    {
        lock(pending.Gate)
        {
            if(dispatchFailed)pending.DispatchFailed=true;
            if(pending.Claimed)return;
            if(pending.Task.IsCompletedSuccessfully){pending.Claimed=true;pending.Task.Result.Dispose();}
            else if(pending.Task.IsFaulted){pending.Claimed=true;_=pending.Task.Exception;}
        }
    }
    private void Clear(bool releasePipeline = true)
    {
        var pending=Interlocked.Exchange(ref _pending,null);
        if(pending is not null){pending.Writing.Dispose();if(pending.Task.IsCompleted)ReleaseResult(pending);}
        _ready = null; _next = 0; _dirty = true; var slots = _slots.ToArray(); _slots.Clear();
        Exception? error = null;
        foreach (var slot in slots) { try { slot.Target.Dispose(); } catch (Exception e) { error ??= e; } try { slot.Lease.Dispose(); } catch (Exception e) { error ??= e; } }
        try { if (releasePipeline) _pipeline?.Dispose(); } catch (Exception e) { error ??= e; } finally { if (releasePipeline) _pipeline = null; Diagnostics.AllocatedBytes = 0; }
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
    public void Dispose() { if (_disposed) return; Check(); try { Detach(); } finally { if (_content is Scene3DGraph graph) graph.Changed -= OnSceneGraphChanged; _disposed = true; ContentChanged = null; FrameRequested = null; } }
    private sealed record Slot(IGpuSurfaceLease Lease, WinUIDirect3D11Interop.Target Target);
}