using TextLayout = MicroSugar.Mxui.Rendering.TextLayout;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.OpenGL;

#if MXUI_GTK4_GL
using PlatformSession = MicroSugar.Mxui.GTK4.Rendering.Gtk4DrawingSession;
namespace MicroSugar.Mxui.GTK4.Rendering.OpenGL;
#else
using PlatformSession = MicroSugar.Mxui.GTK.Rendering.GtkDrawingSession;
namespace MicroSugar.Mxui.GTK.Rendering.OpenGL;
#endif

/// <summary>Opt-in GLArea 2D host. The native binding lives in its GTK-specific
/// partial; input, IME, cursor and accessibility borrow the established host.
/// Owns the GL resources, widgets and glyph adapter, never a GTK context or swap.</summary>
public sealed partial class GtkOpenGlRenderSurfaceHost : global::MicroSugar.Mxui.Typography.IFontCoverageSource, ITextLayoutProvider, IRenderSurfaceHost, IRenderSurfaceTextLayoutFeature, IRenderSurface,
    IRenderSurfaceGpuDrawingFeature, IDeferredGpuSurfaceInteropFeature, IRenderSurfaceExposeHost, IRenderSurfaceResourceRecoveryFeature, IRenderSurfaceFailureFeature
{
    global::MicroSugar.Mxui.Typography.IFontCoverage global::MicroSugar.Mxui.Typography.IFontCoverageSource.FontCoverage => PlatformSession.DetachedCoverage;

    public bool IsRecovering => false;
    public bool IsRecoveryReady => !IsRetired && !_failed;
    public bool RequestRecovery() { RetryGpuDrawing(); return IsRecoveryReady; }
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private SurfaceLayoutLifetime? _layoutOwner;
    private SurfaceLayoutLifetime LayoutOwner => _layoutOwner ??= new(this);
    private readonly long _maximumTextureBytes;
    private readonly Func<long, IGlDrawingBackend> _backendFactory;
    private IRenderSurfaceHost _host = null!;
    private GtkGlyphRasterizer? _text;
    private IGlDrawingBackend? _device;
    private IDrawingSession? _session;
    private bool _disposed, _drawing, _available, _visible, _failed;
#if MXUI_GTK4_GL
    private bool _disposeRequested, _closing;
    private bool IsRetired => _disposed || _disposeRequested;
#else
    private bool IsRetired => _disposed;
#endif
    private readonly RenderSurfaceResourceState _surfaceState = new();
    private uint _deferredFrame;
    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; private set; } = null!;
    public RenderSurfaceInfo Info => _surfaceState.Info;
    public bool IsAvailable => !IsRetired && !_failed && _available;
    public bool IsVisible => !IsRetired && _visible;
    public string BackendName => _device?.BackendName ?? "GTK GLArea / explicitly selected GL GPU 2D";
    // GDK's framebuffer lifetime is owned by GTK. Our private frame is retained
    // for reuse, but every scene frame is full until damage preservation is implemented.
    public bool PreservesContents => false;
    public Exception? LastError { get; private set; }
    public string? Renderer => _device?.Renderer;
    public long TextureBytes => _device?.TextureBytes ?? 0;
    public event EventHandler? StateChanged;
    public event EventHandler? Frame;
    public event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;
    public event Action<Exception>? RenderFailed;

    public GtkOpenGlRenderSurfaceHost(long maximumTextureBytes = 64 * 1024 * 1024)
        : this(null, maximumTextureBytes) { }
    /// <summary>The factory executes with GLArea's context current. Its backend
    /// is owned by this host and is recreated after context loss.</summary>
    public GtkOpenGlRenderSurfaceHost(Func<long, IGlDrawingBackend>? backendFactory, long maximumTextureBytes = 64 * 1024 * 1024)
    {
        if (maximumTextureBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumTextureBytes));
        _maximumTextureBytes = maximumTextureBytes;
        _backendFactory = backendFactory ?? CreateNativeBackend;
        try { InitializeNative(); _text = new(); _host.StateChanged += HostChanged; Refresh(); }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, Dispose); throw; }
    }
    private void Check()
    {
        if (_thread != Environment.CurrentManagedThreadId) throw OffThread("A call");
        if (IsRetired) throw new ObjectDisposedException(nameof(GtkOpenGlRenderSurfaceHost));
    }
    /// <summary>Names the calling thread, so an off-thread GTK signal shows where it came from.</summary>
    private InvalidOperationException OffThread(string source)
    {
        var thread = System.Threading.Thread.CurrentThread;
        return new InvalidOperationException($"Use the GTK GL host on its UI thread. {source} arrived on managed thread {thread.ManagedThreadId} ('{thread.Name ?? "unnamed"}', thread pool: {thread.IsThreadPoolThread}); the host belongs to managed thread {_thread}.");
    }
#if MXUI_GTK4_GL
    private static readonly IRenderSurfaceFeature GlassBackdrop = DrawingOffscreenRenderer.CreateBackdropFeature(new Gtk4DrawingSnapshotBackend());
#else
    private static readonly IRenderSurfaceFeature GlassBackdrop = DrawingOffscreenRenderer.CreateBackdropFeature(new GtkDrawingSnapshotBackend());
#endif
    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
    {
        if (typeof(TFeature) == GlassBackdrop.GetType()) return GlassBackdrop as TFeature;
        Check(); if (this is TFeature feature) return feature;
        // Never advertise the hidden host's CPU drawing or CPU composition cache
        // as a capability of this GPU surface.
        if (typeof(TFeature) == typeof(IRenderSurfaceInputFeature) || typeof(TFeature) == typeof(IRenderSurfaceDirectInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTextInputFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputKeyboardFeature) || typeof(TFeature) == typeof(IRenderSurfaceCursorFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceSemanticFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceNativeOverlayFeature)) return _host.Surface.GetFeature<TFeature>();
        return _device as TFeature;
    }
    private void HostChanged(object? sender, EventArgs e)
    {
#if MXUI_GTK4_GL
        // The wrapped host retires by itself when its native window closes. This host shares its input and widgets,
        // so it retires at the same moment, before GTK's later GLArea notifications can reach them.
        if (_host.PlatformView.IsDisposed) { if (!IsRetired) PlatformView.Dispose(); return; }
#endif
        Refresh();
    }
    private void Refresh(bool invalidate = false)
    {
        if (IsRetired) return;
        var next = ReadNativeInfo(out var available, out var visible);
        var changed = _surfaceState.Update(next, available, invalidate);
        var visibilityChanged = _visible != visible;
        _available = available; _visible = visible;
        if (changed || visibilityChanged) StateChanged?.Invoke(this, EventArgs.Empty);
    }
    private void NativeLost()
    {
        if (IsRetired) return;
        // Called before the toolkit destroys this context. If MakeCurrent cannot
        // recover it, abandon handles instead of deleting against a new context.
        ReleaseDevice(); Refresh(true);
    }
    private void RenderNative()
    {
        if (IsRetired || _drawing || _failed) return;
        try
        {
            Refresh(); if (!IsAvailable || !IsVisible || Info.PixelWidth == 0 || Info.PixelHeight == 0) return;
            MakeCurrentOrThrow(); _device ??= _backendFactory(_maximumTextureBytes)
                ?? throw new InvalidOperationException("The GL backend factory returned null."); _drawing = true;
            DrawingSessionCleanup.Run(() =>
            {
                try { Exposed?.Invoke(this, new RenderSurfaceExposeEventArgs()); Frame?.Invoke(this, EventArgs.Empty); }
                catch (Exception error)
                {
                    DrawingSessionCleanup.Rollback(error, () => (_session as IAbortableDrawingSession)?.Abort(),
                        () => (_device as IDeferredGlDrawingBackend)?.CompleteFrame(false));
                    throw;
                }
            }, () => _session?.Dispose(), () => { _session = null; _drawing = false; }, ScheduleNativeSemantics);
            (_device as IDeferredGlDrawingBackend)?.CompleteFrame(true);
        }
        catch (Exception error) { Fail(error); }
    }
    private void Fail(Exception error)
    {
        _drawing = false; _failed = true; LastError = error;
        try { ReleaseDevice(); } catch { _device?.Abandon(); _device = null; }
        Console.Error.WriteLine("GTK OpenGL 2D: " + error);
        // Never let application error observers escape a native signal callback.
        try { RenderFailed?.Invoke(error); } catch (Exception observerError) { Console.Error.WriteLine(observerError); }
        try { StateChanged?.Invoke(this, EventArgs.Empty); } catch (Exception observerError) { Console.Error.WriteLine(observerError); }
    }
    /// <summary>A new native context replaces any earlier failure. Without one, GTK never emits render,
    /// so this is the only place that can tell the application.</summary>
    private void NativeRealized()
    {
        var error = NativeContextError();
        _failed = error is not null; LastError = error; Refresh(true);
        if (error is not null) Fail(error);
    }
    ITextFormatter ITextLayoutProvider.CreateTextFormatter(TextLayoutRequest paragraph) =>
        global::MicroSugar.Mxui.Typography.TextLayoutProviderExtensions.CreateRetainedFormatter(this, paragraph);

    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        Check();
        var generation = Info.Generation;
        TextLayout Shape(TextLayoutRequest value) => _text!.Create(value, LayoutOwner, generation);
        return AdvancedTextLayout.RequiresComposition(request)
            ? AdvancedTextLayout.CreateFromShaper(Shape, request) : Shape(request);
    }
    public void ResizeGpuDrawing(RenderSurfaceInfo info)
    {
        Check(); ArgumentNullException.ThrowIfNull(info);
        if (_session is not null) throw new InvalidOperationException("Cannot resize an active GL drawing session.");
        // Allocation and eviction are deferred to BeginDraw, when GLArea made its
        // real native context current. Layout/generation checks use Info directly.
    }
    public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame)
    {
        Check(); ArgumentNullException.ThrowIfNull(info);
        if (!_drawing || !IsAvailable || !IsVisible) throw new InvalidOperationException("Draw only inside the current GLArea render callback.");
        if (_session is not null) throw new InvalidOperationException("GPU sessions cannot be nested.");
        if (info.Generation != Info.Generation || info.PixelWidth != Info.PixelWidth || info.PixelHeight != Info.PixelHeight)
            throw new InvalidOperationException("The frame belongs to an obsolete GTK GL surface.");
        return _session = _device!.BeginDraw(info, _text!, LayoutOwner);
    }
    public void SetFrame(Rect rect)
    {
        Check();
#if MXUI_GTK4_GL
        Gtk4NativeDrawingPhase.Run(() => { if (!IsRetired) { SetNativeFrame(rect); Refresh(); } });
#else
        if (_drawing) throw new InvalidOperationException("Layout cannot change during GL drawing.");
        SetNativeFrame(rect); Refresh();
#endif
    }
    public void RequestFrame()
    {
        Check();
        if (!IsAvailable || !IsVisible) return;
        if (!_drawing) { QueueNativeRender(); return; }
        if (_deferredFrame != 0) return;
        // GLArea clears its needs-render flag AFTER emitting the render signal.
        // A scene invalidated by text preparation or continuous rendering must
        // request its next frame after that native callback has returned.
        _deferredFrame = DeferNativeRender(() =>
        {
            _deferredFrame = 0;
            if (IsAvailable && IsVisible) QueueNativeRender();
            return false;
        });
        if (_deferredFrame == 0) throw new InvalidOperationException("GTK failed to defer the next GL frame.");
    }
    public void CancelFrame()
    {
        Check();
        CancelFrameCore();
    }
    private void CancelFrameCore()
    {
        if (_deferredFrame == 0) return;
        var source = _deferredFrame; _deferredFrame = 0;
        RemoveDeferredNativeRender(source);
        // GTK owns requests already queued on GLArea; AutoRender=false keeps
        // those callbacks finite and the controller ignores canceled frames.
    }
    /// <summary>Explicit retry after a context/driver failure. Never falls back to Cairo.</summary>
    public void RetryGpuDrawing()
    {
        Check(); if (_drawing) throw new InvalidOperationException("Cannot retry during drawing.");
        ReleaseDevice(); LastError = NativeContextError(); _failed = LastError is not null; Refresh(true); RequestFrame();
    }
    private void ReleaseDevice()
    {
        var device = _device; if (device is null) return;
        try
        {
            if (TryMakeCurrent()) device.Dispose(); else device.Abandon();
        }
        catch { device.Abandon(); throw; }
        finally
        {
            _device = null;
            if (_layoutOwner is not null) _layoutOwner.Retire();
            _layoutOwner = null;
        }
    }
    public void Dispose()
    {
        if (IsRetired) return; Check();
#if MXUI_GTK4_GL
        if (PlatformView?.IsDisposed == true && !_closing)
        {
            // Views disconnect while the surface can still answer them; they may dispose this host themselves.
            _closing = true;
            try { StateChanged?.Invoke(this, EventArgs.Empty); }
            finally { Dispose(); }
            return;
        }
        _disposeRequested = true;
        if (_host is not null) RetireNativeInput();
        Gtk4NativeDrawingPhase.Run(DisposeNativeResources);
#else
        if (_drawing) throw new InvalidOperationException("Cannot dispose the host during drawing.");
        DisposeNativeResources();
#endif
    }
    private void DisposeNativeResources()
    {
        DrawingSessionCleanup.Run(() => { if (_host is not null) _host.StateChanged -= HostChanged; },
            CancelFrameCore, ReleaseDevice, DetachNative, () => _text?.Dispose(), () => _host?.Dispose(), DisposeNative,
            () => { if (_layoutOwner is not null) _layoutOwner.Retire(); _disposed = true; StateChanged = null; Frame = null; Exposed = null; RenderFailed = null; });
    }
}
