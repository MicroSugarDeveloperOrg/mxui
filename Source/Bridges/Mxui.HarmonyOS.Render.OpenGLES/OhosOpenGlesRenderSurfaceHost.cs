using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.OpenGLES;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.HarmonyOS.Rendering.OpenGLES;

/// <summary>
/// Explicit OpenGL ES 3.0 GPU 2D surface host for HarmonyOS 5.0.
/// Reuses Mxui's shared OpenGlDrawingBackend (MXUI_GLES) and coordinates
/// OhosEglContext foldable resize-rebuild invariants.
/// </summary>
public sealed class OhosOpenGlesRenderSurfaceHost :
    IRenderSurfaceHost,
    IRenderSurface,
    IRenderSurfaceGpuDrawingFeature,
    IRenderSurfaceFailureFeature,
    IRenderSurfacePreShowTextLayoutFeature,
    ITextLayoutProvider,
    IFontCoverageSource,
    IRenderSurfaceExposeHost,
    IRenderSurfacePopupAlphaFeature
{
    public void EnablePopupAlpha()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _host.EnablePopupAlpha();
    }
    private readonly OhosRenderSurfaceHost _host;
    private readonly OhosTextCache _text = new();
    private readonly long _budget;
    private readonly Func<long, IGlDrawingBackend> _backendFactory;
    private readonly IDrawingGlyphRasterizer? _textRasterizer;
    private readonly IOhosEglOps _eglOps;
    private readonly RenderSurfaceResourceState _surfaceState = new();
    private OhosEglContext? _egl;
    private RenderSurfaceInfo? _eglSurfaceInfo;
    private IGlDrawingBackend? _device;
    private bool _available;
    private bool _visible;
    private DeferredGpuDrawingSession? _session;
    private bool _drawing;
    private bool _failed;
    private bool _disposed;

    public OhosOpenGlesRenderSurfaceHost(long maximumTextureBytes = 64 * 1024 * 1024)
        : this(new OhosRenderSurfaceHost(), null, new OhosGlyphRasterizer(), maximumTextureBytes)
    {
    }

    internal OhosOpenGlesRenderSurfaceHost(
        OhosRenderSurfaceHost host,
        Func<long, IGlDrawingBackend>? backendFactory,
        IDrawingGlyphRasterizer? textRasterizer = null,
        long maximumTextureBytes = 64 * 1024 * 1024,
        IOhosEglOps? egl = null)
    {
        if (maximumTextureBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumTextureBytes));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _budget = maximumTextureBytes;
        _textRasterizer = textRasterizer;
        _eglOps = egl ?? NativeOhosEglOps.Instance;
        _backendFactory = backendFactory ?? new Func<long, IGlDrawingBackend>(budget => new OpenGlDrawingBackend(null, budget, GpuColorSpace.Srgb));
        _host.StateChanged += HostChanged;
        _host.Frame += RenderNative;
        Refresh();
    }

    public IRenderSurface Surface => this;
    public IPlatformView PlatformView => _host.PlatformView;
    public RenderSurfaceInfo Info => _surfaceState.Info;
    public bool IsAvailable => !_disposed && !_failed && _available;
    public bool IsVisible => !_disposed && _visible;
    public bool PreservesContents => false;
    public string BackendName => _device?.BackendName ?? "XComponent / HarmonyOS GLES GPU 2D";
    public Exception? LastError { get; private set; }
    public long SubmittedFrames { get; private set; }

    public event EventHandler? StateChanged;
    public event EventHandler? Frame;
    public event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;
    public event Action<Exception>? RenderFailed;

    private static readonly GlassSnapshotFeature GlassBackdrop = new(new OhosDrawingSnapshotBackend());

    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
    {
        if (typeof(TFeature) == typeof(GlassSnapshotFeature)) return GlassBackdrop as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfacePreShowTextLayoutFeature) && !IsAvailable)
            return _disposed || _failed ? null : _host.PreShowText as TFeature;
        if (this is TFeature self) return self;
        if (typeof(TFeature) == typeof(IRenderSurfaceInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTextInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTextInputKeyboardFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceSemanticFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceFrameClockFeature))
            return _host.GetFeature<TFeature>();
        return _host.GetFeature<TFeature>() ?? _device as TFeature;
    }

    public TextLayout? CreateTextLayout(TextLayoutRequest request)
        => IsAvailable ? _text.Create(request, Info.Generation) : null;

    TextLayout ITextLayoutProvider.CreateTextLayout(TextLayoutRequest request)
        => CreateTextLayout(request) ?? throw new NotSupportedException("Text measurement is unavailable.");

    ITextFormatter ITextLayoutProvider.CreateTextFormatter(TextLayoutRequest paragraph)
        => new RetainedParagraph(this, paragraph ?? throw new ArgumentNullException(nameof(paragraph)));

    IFontCoverage? IFontCoverageSource.FontCoverage => OhosFonts.Coverage;

    public void ResizeGpuDrawing(RenderSurfaceInfo info)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(info);
        if (_session is not null) throw new InvalidOperationException("Cannot resize an active GLES frame.");
    }

    public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(info);
        if (!_drawing || _session is not null)
            throw new InvalidOperationException("Begin one session inside the current GLES frame.");
        if (!ReferenceEquals(info, Info))
            throw new InvalidOperationException("Obsolete GLES surface frame.");
        if (_textRasterizer is null)
            throw new NotSupportedException("HarmonyOS OH_Drawing glyph rasterizer is not attached yet.");
        return _session = new DeferredGpuDrawingSession(_device!.BeginDraw(info, _textRasterizer, _text));
    }

    public void SetFrame(Rect rect)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_drawing)
            throw new InvalidOperationException("Cannot change layout during drawing.");
        _host.SetFrame(rect);
        Refresh();
    }

    public void RequestFrame()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsAvailable && IsVisible)
            _host.RequestFrame();
    }

    public void CancelFrame()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _host.CancelFrame();
    }

    internal void ReleaseDevice()
    {
        _eglSurfaceInfo = null;
        var device = _device;
        _device = null;
        try
        {
            if (device is not null && _egl?.MakeCurrentForRelease() is { } current)
                using (current)
                {
                    device.Dispose();
                    device = null;
                }
        }
        finally
        {
            _text.Clear();
            try { _egl?.Dispose(); }
            finally
            {
                _egl = null;
                // Its handles went with the context, or go with the last surface that shares it.
                device?.Abandon();
            }
        }
    }

    private void HostChanged(object? sender, EventArgs e)
    {
        try
        {
            if (!_host.IsAvailable)
                ReleaseDevice();
            Refresh();
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    private void Refresh(bool invalidate = false)
    {
        if (_disposed) return;
        var changed = _surfaceState.Update(_host.Info, _host.IsAvailable, invalidate);
        var visibilityChanged = _visible != _host.IsVisible;
        _available = _host.IsAvailable;
        _visible = _host.IsVisible;
        if (_available) _text.SetGeneration(Info.Generation);
        if (changed || visibilityChanged)
            StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RenderNative(object? sender, EventArgs e)
    {
        if (_disposed || _drawing || _failed) return;
        try
        {
            Refresh();
            if (!IsAvailable || !IsVisible || Info.PixelWidth <= 0 || Info.PixelHeight <= 0)
                return;

            var nativeWindow = _host.NativeWindowHandle;
            if (nativeWindow == 0)
                throw new InvalidOperationException("The HarmonyOS OHNativeWindow is unavailable.");

            var size = (Info.PixelWidth, Info.PixelHeight);
            if (_egl is null)
                _egl = new OhosEglContext(nativeWindow, size, _eglOps, shareContext: true);
            else if (_eglSurfaceInfo is { } old && (old.PixelWidth, old.PixelHeight) != size)
                _egl.ResizeWindowSurfaceIfNeeded(nativeWindow, size);

            _eglSurfaceInfo = Info;
            using var current = _egl.MakeCurrent(restoreWhenEmpty: false);
            _device ??= _backendFactory(_budget) ?? throw new InvalidOperationException("The GLES backend factory returned null.");

            _drawing = true;
            try
            {
                Exposed?.Invoke(this, new RenderSurfaceExposeEventArgs());
                Frame?.Invoke(this, EventArgs.Empty);
                _session?.Dispose();
                var publish = _session?.Completed == true;
                (_device as IDeferredGlDrawingBackend)?.CompleteFrame(publish);
                if (publish)
                {
                    _egl.Swap();
                    SubmittedFrames++;
                }
            }
            catch (Exception error)
            {
                DrawingSessionCleanup.Rollback(error, () => _session?.Abort(),
                    () => (_device as IDeferredGlDrawingBackend)?.CompleteFrame(false));
                throw;
            }
            finally
            {
                _session = null;
                _drawing = false;
            }
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    private void Fail(Exception error)
    {
        _failed = true;
        LastError = error;
        _host.CancelFrame();
        try { ReleaseDevice(); } catch (Exception cleanup) { LastError = new AggregateException(error, cleanup); }
        try { RenderFailed?.Invoke(LastError); } catch (Exception failure) { HarmonyOSErrors.Report(failure); }
        try { StateChanged?.Invoke(this, EventArgs.Empty); } catch (Exception failure) { HarmonyOSErrors.Report(failure); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        if (_drawing)
            throw new InvalidOperationException("Cannot dispose during drawing.");
        _host.StateChanged -= HostChanged;
        _host.Frame -= RenderNative;
        _host.CancelFrame();
        _available = _visible = false;
        StateChanged?.Invoke(this, EventArgs.Empty);
        ReleaseDevice();
        _host.Dispose();
        _disposed = true;
        StateChanged = null;
        Frame = null;
        Exposed = null;
        RenderFailed = null;
    }
}
