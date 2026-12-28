using TextLayout = MicroSugar.Mxui.Rendering.TextLayout;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.IndependentGpu;
using MicroSugar.Mxui.Rendering.OpenGL;
#if MXUI_GTK4_GL
using PlatformSession = MicroSugar.Mxui.GTK4.Rendering.Gtk4DrawingSession;
using InputHost = MicroSugar.Mxui.GTK4.Rendering.Gtk4RenderSurfaceHost;
namespace MicroSugar.Mxui.GTK4.Rendering.OpenGL;
#else
using PlatformSession = MicroSugar.Mxui.GTK.Rendering.GtkDrawingSession;
using InputHost = MicroSugar.Mxui.GTK.Rendering.GtkRenderSurfaceHost;
namespace MicroSugar.Mxui.GTK.Rendering.OpenGL;
#endif

/// <summary>Explicit Linux Wayland HDR producer. GTK supplies layout/input/IME; the
/// driver presents FP16 scRGB through a native subsurface, never GTK's SDR GLArea.</summary>
public sealed class GtkWaylandHdrRenderSurfaceHost : global::MicroSugar.Mxui.Typography.IFontCoverageSource, ITextLayoutProvider, IRenderSurfaceHost, IRenderSurfaceTextLayoutFeature, IRenderSurface,
    IRenderSurfaceGpuDrawingFeature, IDeferredGpuSurfaceInteropFeature, IRenderSurfaceExposeHost,
    IRenderSurfaceResourceRecoveryFeature, IRenderSurfaceFailureFeature
{
    global::MicroSugar.Mxui.Typography.IFontCoverage global::MicroSugar.Mxui.Typography.IFontCoverageSource.FontCoverage => PlatformSession.DetachedCoverage;

    private readonly int _thread = Environment.CurrentManagedThreadId;
    private SurfaceLayoutLifetime? _layoutOwner;
    private SurfaceLayoutLifetime LayoutOwner => _layoutOwner ??= new(this);
    private readonly long _budget;
    private readonly Func<Func<string, nint>, long, IGlDrawingBackend> _backendFactory;
    private InputHost _host = null!;
    private GtkGlyphRasterizer? _text;
    private WaylandCompositionWindow? _window;
    private Task<nint>? _preparing;
    private WaylandHdrEglContext? _egl;
    private IGlDrawingBackend? _device;
    private DeferredGpuDrawingSession? _session;
    private bool _disposed, _failed, _drawing;
    private long _generation, _baseGeneration = -1;
    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; private set; } = null!;
    public RenderSurfaceInfo Info { get; private set; } = new(Size.Zero, 0, 0, 1, 0);
    public bool IsAvailable => !_disposed && !_failed && _host.IsAvailable;
    public bool IsVisible => !_disposed && _host.IsVisible;
    public bool IsRecovering => _preparing is not null;
    public bool IsRecoveryReady => IsAvailable && !IsRecovering;
    public bool PreservesContents => false;
    public string BackendName => _device?.BackendName ?? "Wayland / explicit FP16 scRGB HDR OpenGL";
    public Exception? LastError { get; private set; }
    public event EventHandler? StateChanged;
    public event EventHandler? Frame;
    public event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;
    public event Action<Exception>? RenderFailed;
    public GtkWaylandHdrRenderSurfaceHost(long maximumTextureBytes = 256 * 1024 * 1024)
        : this(null, maximumTextureBytes) { }
    /// <summary>Create an explicit FP16 backend with this host's verified HDR context current.</summary>
    public GtkWaylandHdrRenderSurfaceHost(Func<Func<string, nint>, long, IGlDrawingBackend>? backendFactory,
        long maximumTextureBytes = 256 * 1024 * 1024)
    {
        _backendFactory = backendFactory ?? ((resolve, budget) => new OpenGlDrawingBackend(resolve, budget, GpuColorSpace.ExtendedLinearSrgb));
        if (!OperatingSystem.IsLinux() || OperatingSystem.IsAndroid()) throw new PlatformNotSupportedException("GTK HDR requires Linux Wayland.");
        if (maximumTextureBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumTextureBytes));
        _budget = maximumTextureBytes;
        try
        {
            _host = new(); _text = new();
            var native = ((PlatformView<Gtk.Widget>)_host.PlatformView).View!;
#if MXUI_GTK4_GL
            PlatformView = new PlatformView<Gtk.Widget>(native, native.Handle.DangerousGetHandle(), Dispose);
#else
            PlatformView = new PlatformView<Gtk.Widget>(native, native.Handle, Dispose);
#endif
            _host.StateChanged += Changed; _host.Frame += Render; Refresh();
        }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, Dispose); throw; }
    }
    private static void Post(Action action)
    {
#if MXUI_GTK4_GL
        GLib.Functions.IdleAdd(200, () => { action(); return false; });
#else
        Native.MainLoop.Idle(() => { action(); return false; });
#endif
    }
    private void Check()
    {
        if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Use the HDR host on its GTK UI thread.");
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
    {
        Check(); if (this is TFeature feature) return feature;
        if (typeof(TFeature) == typeof(IRenderSurfaceInputFeature) || typeof(TFeature) == typeof(IRenderSurfaceDirectInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTextInputFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputKeyboardFeature) || typeof(TFeature) == typeof(IRenderSurfaceCursorFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceSemanticFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceNativeOverlayFeature)) return _host.Surface.GetFeature<TFeature>();
        return _device as TFeature;
    }
    private void Refresh(bool force = false)
    {
        if (_disposed || _host is null) return;
        var next = _host.Info;
        if (force || _baseGeneration != next.Generation)
        {
            _baseGeneration = next.Generation;
            Info = new(next.LogicalSize, next.PixelWidth, next.PixelHeight, next.ScaleX, next.ScaleY, ++_generation);
        }
    }
    private void Changed(object? sender, EventArgs args)
    {
        if (_disposed) return;
        try
        {
            if (!_host.IsVisible || !_host.IsAvailable) ReleaseDevice();
            Refresh(); StateChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception error) { Fail(error); }
    }
    private bool Prepare()
    {
        if (_egl is not null) return true;
        if (_preparing is not null) return false;
        var window = _window = _host.CreateWaylandHdrWindow(); var info = Info;
        // Registry roundtrips and GTK role preparation cannot block the GTK thread.
        var pending = _preparing = Task.Run(() => window.CreateWindow(0, info));
        _ = pending.ContinueWith(task => Post(() =>
        {
            _ = task.Exception;
            if (!ReferenceEquals(_preparing, task)) return; // canceled owner retires this lease
            _preparing = null;
            try
            {
                if (task.IsFaulted) throw task.Exception!.GetBaseException();
                if (!IsAvailable || !IsVisible) { ReleaseDevice(); return; }
                _egl = new(window, task.Result);
                Refresh(true); StateChanged?.Invoke(this, EventArgs.Empty); RequestFrame();
            }
            catch (Exception error) { Fail(error); }
        }), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return false;
    }
    private void Render(object? sender, EventArgs args)
    {
        if (_disposed || _failed || _drawing) return;
        try
        {
            Refresh();
            if (!IsAvailable || !IsVisible || Info.PixelWidth <= 0 || Info.PixelHeight <= 0 || !Prepare()) return;
            _window!.Resize(Info); _window.BeforePresent();
            using var current = _egl!.MakeCurrent();
            _device ??= _backendFactory(_egl.GetProcAddress, _budget) ?? throw new InvalidOperationException("The HDR backend factory returned null.");
            if (_device is not IAdvancedColorGpuSurfaceFeature { WorkingColorSpace: GpuColorSpace.ExtendedLinearSrgb }) throw new NotSupportedException("The selected Wayland backend did not provide the requested HDR precision.");
            _drawing = true;
            try
            {
                Exposed?.Invoke(this, new RenderSurfaceExposeEventArgs()); Frame?.Invoke(this, args);
                _session?.Dispose();
                if (_device is IExplicitGlFramePublisher publisher) publisher.CompleteFrame(_session?.Completed == true, 0, false);
                else (_device as IDeferredGlDrawingBackend)?.CompleteFrame(_session?.Completed == true);
                if (_session?.Completed == true) { _egl.Swap(); _window.AfterPresent(); }
            }
            catch (Exception error)
            {
                DrawingSessionCleanup.Rollback(error, () => _session?.Abort(), () => (_device as IDeferredGlDrawingBackend)?.CompleteFrame(false)); throw;
            }
            finally { _session = null; _drawing = false; }
        }
        catch (Exception error) { Fail(error); }
    }
    public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame)
    {
        Check();
        if (!_drawing || _session is not null || !ReferenceEquals(info, Info)) throw new InvalidOperationException("Begin one session inside the current HDR frame.");
        var inner = _device!.BeginDraw(info, _text!, LayoutOwner);
        try
        {
            _window!.GetPixelClip(info, out var x, out var y, out var width, out var height);
            inner.Context.ClipRectangle(new Rect(x / info.ScaleX, y / info.ScaleY, width / info.ScaleX, height / info.ScaleY));
            return _session = new(inner);
        }
        catch { inner.Abort(); throw; }
    }
    ITextFormatter ITextLayoutProvider.CreateTextFormatter(TextLayoutRequest paragraph) =>
        new RetainedParagraph(this, paragraph ?? throw new ArgumentNullException(nameof(paragraph)));

    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        Check();
        var generation = Info.Generation;
        TextLayout Shape(TextLayoutRequest value) => _text!.Create(value, LayoutOwner, generation);
        return AdvancedTextLayout.RequiresComposition(request)
            ? AdvancedTextLayout.CreateFromShaper(Shape, request) : Shape(request);
    }
    public void ResizeGpuDrawing(RenderSurfaceInfo info) { Check(); if (_session is not null) throw new InvalidOperationException("Cannot resize an active HDR session."); }
    public void SetFrame(Rect rect) { Check(); _host.SetFrame(rect); Refresh(); }
    public void RequestFrame() { Check(); if (IsAvailable && IsVisible && _preparing is null) _host.RequestFrame(); }
    public void CancelFrame() { Check(); _host?.CancelFrame(); }
    private void Fail(Exception error)
    {
        if (_disposed) return; _failed = true; LastError = error; _host?.CancelFrame();
        try { ReleaseDevice(); } catch (Exception cleanup) { LastError = new AggregateException(error, cleanup); }
        Console.Error.WriteLine("GTK Wayland HDR: " + LastError);
        try { RenderFailed?.Invoke(LastError); } catch (Exception observer) { Console.Error.WriteLine(observer); }
        try { StateChanged?.Invoke(this, EventArgs.Empty); } catch (Exception observer) { Console.Error.WriteLine(observer); }
    }
    private void ReleaseDevice()
    {
        var window = _window; _window = null; var pending = _preparing; _preparing = null;
        if (window is not null) _host.ReleaseWaylandHdrWindow(window);
        var device = _device; _device = null;
        try
        {
            if (device is not null)
            {
                try { using var current = _egl!.MakeCurrent(cleanup: true); device.Dispose(); }
                catch { _egl?.Dispose(); _egl = null; device.Abandon(); throw; }
            }
        }
        finally
        {
            _egl?.Dispose(); _egl = null;
            // No UI join: preparation may still be waiting for a posted GTK callback.
            if (window is not null)
            {
                if (pending is null || pending.IsCompleted) window.Dispose();
                else _ = pending.ContinueWith(task => { _ = task.Exception; Post(window.Dispose); }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }
    }
    public bool RequestRecovery()
    {
        Check(); if (_drawing) throw new InvalidOperationException("Cannot retry during drawing.");
        ReleaseDevice(); _failed = false; LastError = null; Refresh(true); StateChanged?.Invoke(this, EventArgs.Empty); RequestFrame(); return IsRecoveryReady;
    }
    public void RetryGpuDrawing() => RequestRecovery();
    public void Dispose()
    {
        if (_disposed) return; Check(); if (_drawing) throw new InvalidOperationException("Cannot dispose during drawing.");
        DrawingSessionCleanup.Run(() => { if (_host is not null) { _host.StateChanged -= Changed; _host.Frame -= Render; _host.CancelFrame(); } },
            ReleaseDevice, () => _text?.Dispose(), () => _host?.Dispose(),
            () => { if (_layoutOwner is not null) _layoutOwner.IsDisposed = true; _disposed = true; StateChanged = null; Frame = null; Exposed = null; RenderFailed = null; });
    }
}
