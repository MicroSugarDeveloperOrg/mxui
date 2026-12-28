using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Wasm.Rendering.ThreeD;

/// <summary>Optional GPU-only native Viewport3D host. Reuses the DOM host lifecycle/input;
/// its canvas selects WebGL2, never Canvas2D. Does not advertise a DrawingScene drawing context.</summary>
public sealed class WasmWebGlSurfaceHost : IRenderSurfaceHost, IRenderSurface, IRenderSurfaceGpuFeature, IGpuSurfacePresentationFeature
{
    private readonly WasmRenderSurfaceHost _host = new();
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly HashSet<IGpuSurfaceLease> _leases = new();
    private JSObject? _device;
    private long _generation = -1;
    private bool _disposed, _disposing, _inFrame;
    private int _targets;
    private int _discardHandle;
    private long _bytes;
    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; }
    public bool IsAvailable => !_disposed && !_disposing && _host.IsAvailable;
    public bool IsVisible => !_disposed && !_disposing && _host.IsVisible;
    public RenderSurfaceInfo Info => _host.Info;
    public GpuBackend GpuBackend => GpuBackend.OpenGL;
    public Guid DeviceId { get; private set; } = Guid.NewGuid();
    public event EventHandler? StateChanged;
    public event EventHandler? Frame;
    public static async Task InitializeAsync(string moduleUrl = "/Mxui.Wasm.Render3D/webgl3d.js",
        string renderModuleUrl = "/Mxui.Wasm.Render/render.js")
    {
        await WasmRenderSurfaceHost.InitializeAsync(renderModuleUrl);
        await InitializeBackendAsync(moduleUrl, CancellationToken.None);
    }
    internal static async Task InitializeBackendAsync(string moduleUrl, CancellationToken cancellation)
        => _ = await JSHost.ImportAsync(WebGlInterop.Module, moduleUrl, cancellation);
    public bool UsesWorker { get; }
    public WasmWebGlSurfaceHost() : this(false) { }
    public WasmWebGlSurfaceHost(bool useWorker)
    {
        UsesWorker = useWorker;
        try
        {
            PlatformView = new PlatformView<JSObject>(_host.GetFeature<IWasmCanvasFeature>()!.Canvas, 0, Dispose);
            _host.StateChanged += Changed; _host.Frame += RenderFrame;
            // A detached viewport may still own a device. BFCache suspension keeps it alive.
            _discardHandle = DomApiInterop.OnDocumentDiscard(Dispose);
        }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, _host.Dispose); throw; }
    }
    private void Check(bool allowDisposing = false)
    {
        if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("WebGL resources belong to the browser thread.");
        if (_disposed || (_disposing && !allowDisposing)) throw new ObjectDisposedException(nameof(WasmWebGlSurfaceHost));
    }
    internal JSObject Device
    {
        get
        {
            Check();
            if (!IsAvailable || !IsVisible) throw new NotSupportedException("A connected, visible WebGL canvas is required.");
            if (_device is null)
            {
                _device = UsesWorker ? WebGlWorkerInterop.CreateDevice(_host.GetFeature<IWasmCanvasFeature>()!.Canvas) : WebGlInterop.CreateDevice(_host.GetFeature<IWasmCanvasFeature>()!.Canvas);
                _generation = Info.Generation; DeviceId = Guid.NewGuid();
            }
            if (IsLost(_device)) throw new WebGlDeviceLostException();
            return _device;
        }
    }
    private bool IsLost(JSObject device) => UsesWorker ? WebGlWorkerInterop.IsLost(device) : WebGlInterop.IsLost(device);
    internal JSObject CreatePipeline() => UsesWorker ? WebGlWorkerInterop.CreatePipeline(Device) : WebGlInterop.CreatePipeline(Device);
    internal void DisposePipeline(JSObject pipeline) { if (UsesWorker) WebGlWorkerInterop.DisposePipeline(pipeline); else WebGlInterop.DisposePipeline(pipeline); }
    internal void DisposeTarget(JSObject target) { if (UsesWorker) WebGlWorkerInterop.DisposeTarget(target); else WebGlInterop.DisposeTarget(target); }
    internal bool IsDeviceLost => _device is not null && IsLost(_device);
    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
    {
        // The controller can query capabilities during the final StateChanged notification.
        Check(allowDisposing: true);
        if (_disposing) return null;
        if (this is TFeature feature) return feature;
        // In particular, no IDrawingSurfaceFeature or independent-animation capability is advertised.
        return _host.GetFeature<TFeature>();
    }
    public IGpuSurfaceLease CreateGpuSurface(int pixelWidth, int pixelHeight)
    {
        Check(); var device = Device;
        if (pixelWidth <= 0 || pixelHeight <= 0 || pixelWidth > 4096 || pixelHeight > 4096) throw new ArgumentOutOfRangeException(nameof(pixelWidth));
        var bytes = checked((long)pixelWidth * pixelHeight * 8); // RGBA8 + depth24/stencil8, including pending-release targets.
        if (_targets >= 3 || _bytes + bytes > 64L * 1024 * 1024) throw new InvalidOperationException("WebGL target count/color+depth budget exceeded.");
        var target = new WasmWebGlSurfaceResource(this, UsesWorker ? WebGlWorkerInterop.CreateTarget(device, pixelWidth, pixelHeight) : WebGlInterop.CreateTarget(device, pixelWidth, pixelHeight));
        var generation = Info.Generation; var id = DeviceId; GpuSurfaceLease<WasmWebGlSurfaceResource>? lease = null;
        var counted = false;
        try
        {
            lease = new(new(GpuBackend, id, generation, pixelWidth, pixelHeight, GpuPixelFormat.Rgba8,
                    origin: GpuSurfaceOrigin.BottomLeft, scaleX: Info.ScaleX, scaleY: Info.ScaleY), target,
                resource =>
                {
                    try { resource.Release(); }
                    finally
                    {
                        if (counted) { counted = false; _targets--; _bytes -= bytes; }
                        if (lease is not null) _leases.Remove(lease);
                    }
                }, () => !_disposed && !_disposing && IsAvailable && Info.Generation == generation && DeviceId == id,
                new OrderedGpuQueueSynchronization());
            _targets++; _bytes += bytes; counted = true; _leases.Add(lease); return lease;
        }
        catch (Exception error)
        {
            DrawingSessionCleanup.Rollback(error, () => { if (lease is not null) lease.Dispose(); else target.Release(); }); throw;
        }
    }
    public bool CanImport(GpuSurfaceDescriptor descriptor)
    {
        Check(); return IsAvailable && _device is not null && !IsLost(_device) && descriptor.Backend == GpuBackend.OpenGL &&
            descriptor.DeviceId == DeviceId && descriptor.QueueId == DeviceId && descriptor.Generation == Info.Generation && descriptor.Format == GpuPixelFormat.Rgba8 &&
            descriptor.AlphaMode == GpuAlphaMode.Premultiplied && descriptor.ColorSpace == GpuColorSpace.Srgb && descriptor.Origin == GpuSurfaceOrigin.BottomLeft;
    }
    public bool TryPresent(IGpuSurfaceLease surface, Rect destination)
    {
        Check();
        if (!_inFrame) throw new InvalidOperationException("GPU presentation is only valid inside the host frame callback.");
        if (!surface.IsValid || !CanImport(surface.Descriptor) || !surface.TryAcquireRead(out var read)) return false;
        using (read)
        {
            var resource = read!.GetResource<WasmWebGlSurfaceResource>();
            if (!ReferenceEquals(resource.Owner, this)) throw new NotSupportedException("Foreign WebGL context target.");
            if (destination.Width <= 0 || destination.Height <= 0) return false;
            var x = checked((int)Math.Round(destination.X * Info.ScaleX)); var width = checked((int)Math.Round(destination.Width * Info.ScaleX));
            var top = checked((int)Math.Round(destination.Y * Info.ScaleY)); var height = checked((int)Math.Round(destination.Height * Info.ScaleY));
            try { if (UsesWorker) WebGlWorkerInterop.Present(Device, resource.Target, x, Info.PixelHeight - top - height, width, height); else WebGlInterop.Present(Device, resource.Target, x, Info.PixelHeight - top - height, width, height); }
            catch (JSException error) when (IsDeviceLost) { throw new WebGlDeviceLostException(error); }
            return true;
        }
    }
    public void SetFrame(Rect rect) { Check(); _host.SetFrame(rect); }
    public void RequestFrame() { Check(); _host.RequestFrame(); }
    public void CancelFrame() { if (!_disposed) _host.CancelFrame(); }
    private void RenderFrame(object? sender, EventArgs args)
    { if (_disposed || _disposing) return; _inFrame = true; try { Frame?.Invoke(this, args); } finally { _inFrame = false; } }
    private void Changed(object? sender, EventArgs args)
    {
        if (_disposed || _disposing) return;
        if (_generation != Info.Generation || !IsAvailable || !IsVisible)
        {
            DrawingSessionCleanup.Run(
                () => DrawingSessionCleanup.DisposeAll(_leases.ToArray()),
                () => { if (_device is not null && (!IsAvailable || !IsVisible || IsDeviceLost)) ReleaseDevice(); },
                () => _generation = Info.Generation,
                () => StateChanged?.Invoke(this, args));
            return;
        }
        StateChanged?.Invoke(this, args);
    }
    private void ReleaseDevice()
    {
        var device = _device; _device = null; DeviceId = Guid.NewGuid();
        if (device is not null) try { if (UsesWorker) WebGlWorkerInterop.DisposeDevice(device); else WebGlInterop.DisposeDevice(device); } finally { device.Dispose(); }
    }
    public void Dispose()
    {
        if (_disposed || _disposing) return; Check();
        if (_inFrame) throw new InvalidOperationException("Cannot dispose a WebGL host during presentation.");
        _disposing = true;
        try
        {
            DrawingSessionCleanup.Run(
                () => StateChanged?.Invoke(this, EventArgs.Empty),
                () => DrawingSessionCleanup.DisposeAll(_leases.ToArray()),
                ReleaseDevice,
                () => DomApiInterop.Off(_discardHandle),
                () => { if (UsesWorker) WebGlWorkerInterop.Shutdown(_host.GetFeature<IWasmCanvasFeature>()!.Canvas); },
                () => { _host.StateChanged -= Changed; _host.Frame -= RenderFrame; _host.Dispose(); });
        }
        finally { _disposed = true; StateChanged = null; Frame = null; }
    }
}

/// <summary>Platform-specific handle; borrow Target only within a GPU read/write scope.
/// In worker mode Target is only an opaque RPC identity. Its texture/FBO never
/// leaves that worker context and cannot be imported by another canvas or Canvas2D.</summary>
public sealed class WasmWebGlSurfaceResource
{
    internal WasmWebGlSurfaceHost Owner { get; }
    public JSObject Target { get; }
    internal WasmWebGlSurfaceResource(WasmWebGlSurfaceHost owner, JSObject target) { Owner = owner; Target = target; }
    internal void Release() { try { Owner.DisposeTarget(Target); } finally { Target.Dispose(); } }
}

public sealed class WebGlDeviceLostException : InvalidOperationException
{
    public WebGlDeviceLostException() : base("WebGL context was lost; recreate the surface generation.") { }
    public WebGlDeviceLostException(Exception inner) : base("WebGL context was lost; recreate the surface generation.", inner) { }
}
