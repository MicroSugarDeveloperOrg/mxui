using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Rendering.Composition;

#if MXUI_WEBGL2 || MXUI_WASM_SKIA

#if MXUI_WEBGL2
namespace MicroSugar.Mxui.Wasm.Rendering.WebGL2;
#else
namespace MicroSugar.Mxui.Wasm.Rendering.Skia;
#endif

#if MXUI_WEBGL2
public static class WasmWebGl2DrawingRegistration
{
    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder, GpuColorSpace colorSpace)
        => WasmRenderRegistration.UseRender(builder).UseRender(options =>
        {
            if (colorSpace != GpuColorSpace.ExtendedDisplayP3) throw new NotSupportedException("Browser HDR uses explicit FP16 Display P3 with WebGPU extended presentation.");
            options.NativeGpu = true;
            options.Register(new RenderBackendRegistration("Wasm:NativeGpu:HDR", RenderDrawingMode.NativeGpu,
                _ => new WasmWebGl2DrawingHost(colorSpace), renderer => renderer.UseGpu2DRender(),
                new ApplicationInitialization(WasmRenderRegistration.DrawingInitializationKey,
                    (_, token) => WasmWebGl2DrawingHost.InitializeBackendAsync("/Mxui.Wasm.Render.WebGL2/gpu2d.js", token, true),
                    configurationKey: "WebGL2:HDR", dependencies: new[] { WasmRenderRegistration.SurfaceInitializationKey })));
        });
    public static ApplicationBuilder UseWasmWebGl2Drawing(this ApplicationBuilder builder,
        string renderModuleUrl = "/Mxui.Wasm.Render/render.js", string drawingModuleUrl = "/Mxui.Wasm.Render.WebGL2/gpu2d.js")
        => builder.UseNativeGPURender(renderModuleUrl, drawingModuleUrl);
    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder)
        => builder.UseNativeGPURender("/Mxui.Wasm.Render/render.js", "/Mxui.Wasm.Render.WebGL2/gpu2d.js");
    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder,
        string renderModuleUrl, string drawingModuleUrl = "/Mxui.Wasm.Render.WebGL2/gpu2d.js")
        => WasmRenderRegistration.UseRender(builder, renderModuleUrl).UseRender(options =>
        {
            options.NativeGpu = true;
            options.Register(new RenderBackendRegistration("Wasm:NativeGpu:" + drawingModuleUrl, RenderDrawingMode.NativeGpu,
                _ => new WasmWebGl2DrawingHost(), renderer => renderer.UseGpu2DRender(),
                new ApplicationInitialization(WasmRenderRegistration.DrawingInitializationKey,
                    (_, token) => WasmWebGl2DrawingHost.InitializeBackendAsync(drawingModuleUrl, token),
                    configurationKey: "WebGL2:" + drawingModuleUrl, dependencies: new[] { WasmRenderRegistration.SurfaceInitializationKey })));
        });
}
#elif MXUI_WASM_SKIA
public static class WasmSkiaDrawingRegistration
{
    public static ApplicationBuilder UseSkiaRender(this ApplicationBuilder builder, GpuColorSpace colorSpace)
        => WasmRenderRegistration.UseRender(builder).UseRender(options =>
        {
            if (colorSpace != GpuColorSpace.ExtendedDisplayP3) throw new NotSupportedException("Browser HDR uses explicit FP16 Display P3 with WebGPU extended presentation.");
            options.Skia = true; options.NativeGpu = true;
            options.Register(new RenderBackendRegistration("Wasm:SkiaGpu:HDR", RenderDrawingMode.SkiaGpu,
                _ => new WasmSkiaGpuDrawingHost(colorSpace), renderer => renderer.UseGpu2DRender(),
                new ApplicationInitialization(WasmRenderRegistration.DrawingInitializationKey,
                    (_, token) => WasmSkiaGpuDrawingHost.InitializeBackendAsync("/Mxui.Wasm.Render.Skia/skia-gpu.js", token, true),
                    configurationKey: "Skia:HDR", dependencies: new[] { WasmRenderRegistration.SurfaceInitializationKey })));
        });
    public static ApplicationBuilder UseWasmSkiaDrawing(this ApplicationBuilder builder,
        string renderModuleUrl = "/Mxui.Wasm.Render/render.js", string drawingModuleUrl = "/Mxui.Wasm.Render.Skia/skia-gpu.js")
        => builder.UseSkiaRender(renderModuleUrl, drawingModuleUrl).UseRender(options => options.NativeGpu = true);
    public static ApplicationBuilder UseNativeGPURender(this ApplicationBuilder builder, bool enabled = true)
        => builder.UseRender(options => options.NativeGpu = enabled);
    /// <summary>CanvasKit currently supplies the GPU route only; pair with UseNativeGPURender.
    /// Software Skia is explicitly unsupported instead of falling back to Canvas2D.</summary>
    public static ApplicationBuilder UseSkiaRender(this ApplicationBuilder builder,
        string renderModuleUrl = "/Mxui.Wasm.Render/render.js", string drawingModuleUrl = "/Mxui.Wasm.Render.Skia/skia-gpu.js")
        => WasmRenderRegistration.UseRender(builder, renderModuleUrl).UseRender(options =>
        {
            options.Skia = true;
            options.Register(new RenderBackendRegistration("Wasm:SkiaGpu:" + drawingModuleUrl, RenderDrawingMode.SkiaGpu,
                _ => new WasmSkiaGpuDrawingHost(), renderer => renderer.UseGpu2DRender(),
                new ApplicationInitialization(WasmRenderRegistration.DrawingInitializationKey,
                    (_, token) => WasmSkiaGpuDrawingHost.InitializeBackendAsync(drawingModuleUrl, token),
                    configurationKey: "Skia:" + drawingModuleUrl, dependencies: new[] { WasmRenderRegistration.SurfaceInitializationKey })));
        });
}
#endif

/// <summary>Opt-in WebGL2 drawing for a complete DrawingScene. Owns a canvas that
/// never selects Canvas2D, while borrowing the established DOM/input/semantic host.</summary>
#if MXUI_WEBGL2
public sealed partial class WasmWebGl2DrawingHost
#else
public sealed partial class WasmSkiaGpuDrawingHost
#endif
    : IRenderSurfaceHost, IRenderSurface, IRenderSurfaceResourceRecoveryFeature, IRenderSurfaceGpuDrawingFeature, global::MicroSugar.Mxui.Typography.IFontCoverageSource, IDetachedLayoutSource, IRenderSurfaceTransientPreShowTextLayoutFeature, IDeferredGpuSurfaceInteropFeature
{
    global::MicroSugar.Mxui.Typography.IFontCoverage global::MicroSugar.Mxui.Typography.IFontCoverageSource.FontCoverage => WasmDrawingSession.BrowserCoverage;

    private readonly WasmRenderSurfaceHost _host;
    private readonly int _discardHandle;
    private SurfaceLayoutLifetime _layoutOwner;
    private readonly WasmTextLayoutCache _layouts;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    public GpuColorSpace WorkingColorSpace { get; }
    private WasmDrawingSession? _session;
    private long _generation = -1;
    private bool _inFrame, _disposing, _disposed;
    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; }
    public bool IsAvailable => !_disposed && !_disposing && _host.IsAvailable;
    public bool IsVisible => !_disposed && !_disposing && _host.IsVisible;
    public RenderSurfaceInfo Info => _host.Info;
    #if MXUI_WEBGL2
    public string BackendName => "Wasm WebGL2 / batched GPU 2D";
    private const string DefaultModuleUrl = "/Mxui.Wasm.Render.WebGL2/gpu2d.js";
#else
    public string BackendName => "Wasm Skia / CanvasKit WebGL2";
    private const string DefaultModuleUrl = "/Mxui.Wasm.Render.Skia/skia-gpu.js";
#endif
    // Browser backbuffers are not retained. Force complete scene frames; never
    // accept damage culling that would erase unchanged controls after presentation.
    public bool PreservesContents => false;
    public event EventHandler? StateChanged;
    public event EventHandler? Frame;
    private JSObject Canvas => _host.GetFeature<IWasmCanvasFeature>()!.Canvas;

    public static async Task InitializeAsync(string moduleUrl = DefaultModuleUrl)
    {
        await WasmRenderSurfaceHost.InitializeAsync();
        await InitializeBackendAsync(moduleUrl, CancellationToken.None);
    }
    internal static async Task InitializeBackendAsync(string moduleUrl, CancellationToken cancellation, bool hdr = false)
    {
        // The GPU module already imports drawing.js. Bind its private Canvas2D
        // snapshot exports as well, without taking a 2D context on the live canvas.
        await WasmRenderSurfaceHost.InitializeDrawingAsync("/Mxui.Wasm.Render/drawing.js", cancellation);
        _ = await JSHost.ImportAsync(WasmDrawingInterop.Module, moduleUrl, cancellation);
#if MXUI_WASM_SKIA
        await GpuInterop.Initialize();
        cancellation.ThrowIfCancellationRequested();
#endif
        if (hdr) { await GpuInterop.InitializeHdr(); cancellation.ThrowIfCancellationRequested(); }
    }
    #if MXUI_WEBGL2
    public WasmWebGl2DrawingHost()
        : this(GpuColorSpace.Srgb) { }
    public WasmWebGl2DrawingHost(GpuColorSpace colorSpace)
#else
    public WasmSkiaGpuDrawingHost()
        : this(GpuColorSpace.Srgb) { }
    public WasmSkiaGpuDrawingHost(GpuColorSpace colorSpace)
#endif
    {
        if (colorSpace is not (GpuColorSpace.Srgb or GpuColorSpace.ExtendedDisplayP3)) throw new NotSupportedException("Select sRGB or extended Display P3 GPU presentation.");
        WorkingColorSpace = colorSpace;
        _host = new();
        _layoutOwner = new(this);
        _layouts = new(_layoutOwner);
        try
        {
            PlatformView = new PlatformView<JSObject>(Canvas, 0, Dispose);
            if (colorSpace == GpuColorSpace.ExtendedDisplayP3) GpuInterop.ConfigureHdr(Canvas);
            _host.StateChanged += Changed; _host.Frame += OnFrame;
            _discardHandle = DomApiInterop.OnDocumentDiscard(Dispose);
        }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, _host.Dispose); throw; }
    }
    private void Check()
    {
        if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("WebGL2 drawing belongs to its browser thread.");
        if (_disposed) throw new ObjectDisposedException(GetType().Name);
    }
    private static readonly IRenderSurfaceFeature GlassBackdrop = DrawingOffscreenRenderer.CreateBackdropFeature(new WasmDrawingSnapshotBackend());
    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
    {
        if (typeof(TFeature) == GlassBackdrop.GetType()) return GlassBackdrop as TFeature;
        Check();
        if (this is TFeature feature) return feature;
        // The default host has no drawing feature. Only input, semantics and DOM
        // capabilities are forwarded; GPU drawing requires UseGpu2DRender().
        return _host.GetFeature<TFeature>();
    }
    public bool IsRecovering => false;
    public bool IsRecoveryReady => !_disposing && !_disposed && _host.IsRecoveryReady;

    public bool RequestRecovery()
    {
        Check();
        if (_disposing || _inFrame) return false;
        // The controller explicitly retries the transfer after resource recovery.
        // Reset retires the transport and clears its failure before that call.
        var retryTransfer = CanRetryTriangleWorker;
        ResetTriangleWorker();
        _layouts.Clear();
        GpuInterop.DisposeCanvas(Canvas);
        _layoutOwner.Retire();
        _layoutOwner = new(this);
        _meshDevice = Guid.NewGuid();
        _generation = -1;
        if (WorkingColorSpace == GpuColorSpace.ExtendedDisplayP3) GpuInterop.ConfigureHdr(Canvas);
        if (!_host.RequestRecovery()) return false;
        _triangleRetryPending = retryTransfer;
        return true;
    }

    public void ResizeGpuDrawing(RenderSurfaceInfo info)
    {
        Check();
        if (info is null) throw new ArgumentNullException(nameof(info));
        if (_session is not null) throw new InvalidOperationException("Cannot resize an active GPU frame.");
        if (_generation != info.Generation) { _layouts.Clear(); _generation = info.Generation; }
    }
    public TextLayout? CreateTextLayout(TextLayoutRequest request)
    {
        Check();
        // Measuring uses a separate 2D context and does not initialize the GPU backbuffer.
        var generation = _generation < 0 ? Info.Generation : _generation;
        return WasmDrawingSession.MeasureTextLayout(Canvas, request, _layouts, _layoutOwner, generation);
    }
    public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame)
    {
        Check();
        if (!_inFrame || !IsAvailable || !IsVisible) throw new InvalidOperationException("Draw during an available browser frame.");
        if (_session is not null) throw new InvalidOperationException("GPU drawing cannot be nested.");
        ResizeGpuDrawing(info);
        return _session = new WasmDrawingSession(Canvas, info, _layoutOwner, _layouts, null, () => _session = null, DeviceId, WorkingColorSpace);
    }
    public void SetFrame(Rect rect) { Check(); _host.SetFrame(rect); }
    public void RequestFrame() { Check(); _host.RequestFrame(); }
    public void CancelFrame() { if (!_disposed) _host.CancelFrame(); }
    private void OnFrame(object? sender, EventArgs args)
    {
        if (_disposed || _disposing || _inFrame) return;
        _inFrame = true;
        DrawingSessionCleanup.Run(() =>
        {
            Frame?.Invoke(this, args); _session?.Dispose();
            if (WorkingColorSpace == GpuColorSpace.ExtendedDisplayP3) GpuInterop.PresentHdr(Canvas);
        }, () => _session?.Dispose(), () => { _session = null; _inFrame = false; });
    }
    private void Changed(object? sender, EventArgs args)
    {
        if (_disposed || _disposing) return;
        // Keep one bounded worker across resize/DPI generations. Only the UI
        // targets change; old bitmap tickets are retired by their write scopes.
        if (!IsAvailable) ResetTriangleWorker();
        if (_generation != Info.Generation) { _layouts.Clear(); _generation = Info.Generation; }
        StateChanged?.Invoke(this, args);
    }
    public void Dispose()
    {
        if (_disposed || _disposing) return; Check();
        if (_inFrame) throw new InvalidOperationException("Cannot dispose a host during GPU drawing.");
        _disposing = true;
        DrawingSessionCleanup.Run(() => DomApiInterop.Off(_discardHandle),
            ResetTriangleWorker, _layouts.Clear, () => GpuInterop.DisposeCanvas(Canvas),
            () => { _host.StateChanged -= Changed; _host.Frame -= OnFrame; }, _host.Dispose,
            () => { _layoutOwner.Retire(); _disposed = true; _disposing = false; StateChanged = null; Frame = null; });
    }
    private static partial class GpuInterop
    {
        [JSImport("initializeHdr", WasmDrawingInterop.Module)]
        internal static partial Task InitializeHdr();
        [JSImport("configureHdr", WasmDrawingInterop.Module)]
        internal static partial void ConfigureHdr(JSObject canvas);
        [JSImport("publishHdr", WasmDrawingInterop.Module)]
        internal static partial void PresentHdr(JSObject canvas);
        #if MXUI_WASM_SKIA
        [JSImport("initialize", WasmDrawingInterop.Module)]
        internal static partial Task Initialize();
#endif
        [JSImport("disposeCanvas", WasmDrawingInterop.Module)]
        internal static partial void DisposeCanvas(JSObject canvas);
    }
}

#endif
