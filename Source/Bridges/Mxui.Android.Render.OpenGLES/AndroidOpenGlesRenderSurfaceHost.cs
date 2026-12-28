using global::Android.Content;
using global::Android.OS;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.OpenGLES;
using AView = global::Android.Views.View;

namespace MicroSugar.Mxui.Android.Rendering.OpenGLES;

/// <summary>Explicit ES 3 GPU 2D producer. Reuses SurfaceView, input, IME and
/// accessibility without enabling software Canvas or HWUI on that Surface.
/// Create and dispose on the Activity main thread before Activity destruction.</summary>
public sealed class AndroidOpenGlesRenderSurfaceHost : global::MicroSugar.Mxui.Typography.IFontCoverageSource, ITextLayoutProvider, IRenderSurfaceHost, IRenderSurfaceTransientPreShowTextLayoutFeature, IRenderSurface,
    IRenderSurfaceGpuDrawingFeature, IDeferredGpuSurfaceInteropFeature, IRenderSurfaceExposeHost, IRenderSurfacePopupAlphaFeature
{
    global::MicroSugar.Mxui.Typography.IFontCoverage global::MicroSugar.Mxui.Typography.IFontCoverageSource.FontCoverage => AndroidDrawingSession.DetachedCoverage;

    public void EnablePopupAlpha()
    {
        Check();
        if (_hdr) throw new NotSupportedException("Android HDR GLES surfaces cannot be used as transparent popups. No software fallback is performed.");
        _host.EnablePopupAlpha();
    }
    private SurfaceLayoutLifetime? _layoutOwner;
    private SurfaceLayoutLifetime LayoutOwner => _layoutOwner ??= new(this);
    private readonly long _budget;
    private readonly bool _hdr;
    private IDisposable? _colorMode;
    private readonly Func<long, IGlDrawingBackend> _backendFactory;
    private readonly AndroidGlyphRasterizer _text = new();
    private AndroidRenderSurfaceHost _host = null!;
    private AndroidEglContext? _egl;
    private RenderSurfaceInfo? _eglSurfaceInfo;
    private IGlDrawingBackend? _device;
    private DeferredGpuDrawingSession? _session;
    private bool _disposed, _drawing, _failed, _available, _visible;
    private readonly RenderSurfaceResourceState _surfaceState = new();
    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; private set; } = null!;
    public RenderSurfaceInfo Info => _surfaceState.Info;
    public bool IsAvailable => !_disposed && !_failed && _available;
    public bool IsVisible => !_disposed && _visible;
    public bool PreservesContents => false;
    public string BackendName => _device?.BackendName ?? "SurfaceView / explicitly selected GLES GPU 2D";
    public Exception? LastError { get; private set; }
    public string? Renderer => _device?.Renderer;
    public long TextureBytes => _device?.TextureBytes ?? 0;
    public long SubmittedFrames { get; private set; }
    public event EventHandler? StateChanged;
    public event EventHandler? Frame;
    public event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;
    public event Action<Exception>? RenderFailed;
    public AndroidOpenGlesRenderSurfaceHost(Context context, bool transparentOverlay = false, long maximumTextureBytes = 64 * 1024 * 1024)
        : this(context, null, transparentOverlay, maximumTextureBytes, GpuColorSpace.Srgb) { }
    public AndroidOpenGlesRenderSurfaceHost(Context context, GpuColorSpace colorSpace, bool transparentOverlay = false, long maximumTextureBytes = 256 * 1024 * 1024)
        : this(context, null, transparentOverlay, maximumTextureBytes, colorSpace) { }
    /// <summary>The factory runs with this host's EGL context current. The host
    /// owns its result; no Skia/native drawing dependency is added by default.</summary>
    public AndroidOpenGlesRenderSurfaceHost(Context context, Func<long, IGlDrawingBackend>? backendFactory,
        bool transparentOverlay = false, long maximumTextureBytes = 64 * 1024 * 1024)
        : this(context, backendFactory, transparentOverlay, maximumTextureBytes, GpuColorSpace.Srgb) { }
    public AndroidOpenGlesRenderSurfaceHost(Context context, Func<long, IGlDrawingBackend>? backendFactory,
        bool transparentOverlay, long maximumTextureBytes, GpuColorSpace colorSpace)
    {
        if (maximumTextureBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumTextureBytes));
        if (colorSpace is not (GpuColorSpace.Srgb or GpuColorSpace.ExtendedLinearSrgb) || colorSpace != GpuColorSpace.Srgb && transparentOverlay) throw new NotSupportedException("Android HDR requires an FP16 GLES backend and an opaque SurfaceView.");
        _hdr = colorSpace == GpuColorSpace.ExtendedLinearSrgb;
        _budget = maximumTextureBytes; Check();
        _backendFactory = backendFactory ?? (budget => new OpenGlDrawingBackend(null, budget, colorSpace));
        try
        {
            if (_hdr) { if (!OperatingSystem.IsAndroidVersionAtLeast(33)) throw new PlatformNotSupportedException("Android HDR requires API 33."); _colorMode = AndroidHdrWindow.Acquire(); }
            _host = new(context, false, transparentOverlay, false, externalProducer: true, highPrecision: _hdr);
            var view = ((PlatformView<AView>)_host.PlatformView).View!;
            PlatformView = new PlatformView<AView>(view, 0, Dispose);
            _host.StateChanged += HostChanged; _host.Frame += RenderNative; Refresh();
        }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, Dispose); throw; }
    }
    private void Check()
    {
        if (Looper.MyLooper() != Looper.MainLooper) throw new InvalidOperationException("Use the GLES host on the Android main thread.");
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
    private AndroidFrameRecovery? _recovery;

    private bool RecoverFrame()
    {
        if (_disposed || _drawing) return false;
        RetryGpuDrawing();
        return !_failed;
    }

    private static readonly GlassSnapshotFeature GlassBackdrop = new(new AndroidDrawingSnapshotBackend());
    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
    {
        if (AndroidFrameRecovery.Handles<TFeature>())
            return (_recovery ??= new(() => LastError, () => IsAvailable, RecoverFrame)) as TFeature;
        if (typeof(TFeature) == typeof(GlassSnapshotFeature)) return GlassBackdrop as TFeature;
        Check(); if (this is TFeature feature) return feature;
        if (typeof(TFeature) == typeof(IRenderSurfaceInputFeature) || typeof(TFeature) == typeof(IRenderSurfaceDirectInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTextInputKeyboardFeature) || typeof(TFeature) == typeof(IRenderSurfaceInitialFocusFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTextInputFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextEditingFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceSemanticFeature) || typeof(TFeature) == typeof(IRenderSurfaceCursorFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceNativeOverlayFeature)) return _host.GetFeature<TFeature>();
        return _device as TFeature;
    }
    private void HostChanged(object? sender, EventArgs args)
    {
        try { if (!_host.IsAvailable) ReleaseDevice(); Refresh(); }
        catch (Exception error) { Fail(error); }
    }
    private void Refresh(bool invalidate = false)
    {
        if (_disposed || _host is null) return;
        var next = _host.Info;
        var changed = _surfaceState.Update(next, _host.IsAvailable, invalidate);
        var visibility = _visible != _host.IsVisible; _available = _host.IsAvailable; _visible = _host.IsVisible;
        if (changed || visibility) StateChanged?.Invoke(this, EventArgs.Empty);
    }
    private void RenderNative(object? sender, EventArgs args)
    {
        if (_disposed || _drawing || _failed) return;
        try
        {
            Refresh(); if (!IsAvailable || !IsVisible || Info.PixelWidth <= 0 || Info.PixelHeight <= 0) return;
            var holder = ((IAndroidSurfaceFeature)_host).Holder;
            if (_hdr) { if (!OperatingSystem.IsAndroidVersionAtLeast(33)) throw new PlatformNotSupportedException("Android HDR requires API 33."); AndroidHdrWindow.Validate(requireActive: true); }
            var nativeSurface = holder.Surface ?? throw new InvalidOperationException("The Android Surface is unavailable.");
            var info = Info;
            if (_egl is null) _egl = new(nativeSurface, _hdr);
            else if (_eglSurfaceInfo is { } old)
                _egl.ResizeWindowSurfaceIfNeeded(nativeSurface, _hdr,
                    (old.PixelWidth, old.PixelHeight), (info.PixelWidth, info.PixelHeight));
            _eglSurfaceInfo = info;
            using var current = _egl.MakeCurrent();
            _device ??= _backendFactory(_budget) ?? throw new InvalidOperationException("The GLES backend factory returned null.");
            if (_hdr && _device is not IAdvancedColorGpuSurfaceFeature { WorkingColorSpace: GpuColorSpace.ExtendedLinearSrgb }) throw new NotSupportedException("The selected backend did not provide the requested HDR working space.");
            _drawing = true;
            try
            {
                Exposed?.Invoke(this, new RenderSurfaceExposeEventArgs()); Frame?.Invoke(this, EventArgs.Empty);
                _session?.Dispose();
                if (_hdr && _device is IExplicitGlFramePublisher publisher) publisher.CompleteFrame(_session?.Completed == true, 0, false);
                else (_device as IDeferredGlDrawingBackend)?.CompleteFrame(_session?.Completed == true);
                // Disposing a drawing session only finishes commands. Publish only
                // after every callback succeeds, and never publish aborted frames.
                if (_session?.Completed == true) { _egl.Swap(); SubmittedFrames++; }
            }
            catch (Exception error)
            {
                DrawingSessionCleanup.Rollback(error, () => _session?.Abort(),
                    () => (_device as IDeferredGlDrawingBackend)?.CompleteFrame(false)); throw;
            }
            finally { _session = null; _drawing = false; }
        }
        catch (Exception error) { Fail(error); }
    }
    private void Fail(Exception error)
    {
        _failed = true; LastError = error; _host.CancelFrame();
        try { ReleaseDevice(); } catch (Exception cleanup) { LastError = new AggregateException(error, cleanup); }
        Console.Error.WriteLine("Android GLES GPU 2D: " + LastError);
        try { RenderFailed?.Invoke(LastError); } catch (Exception observer) { Console.Error.WriteLine(observer); }
        try { StateChanged?.Invoke(this, EventArgs.Empty); } catch (Exception observer) { Console.Error.WriteLine(observer); }
    }
    private void ReleaseDevice()
    {
        _eglSurfaceInfo = null;
        var device = _device; _device = null;
        try
        {
            if (device is not null)
            {
                try { using var current = _egl!.MakeCurrentForRelease(); device.Dispose(); }
                catch
                {
                    // Abandon callbacks must never return an external decoder image
                    // while a still-live unbound context can continue sampling it.
                    try { _egl?.Dispose(); }
                    finally { _egl = null; device.Abandon(); }
                    throw;
                }
            }
        }
        finally { _egl?.Dispose(); _egl = null; }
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
    public void ResizeGpuDrawing(RenderSurfaceInfo info)
    {
        Check(); ArgumentNullException.ThrowIfNull(info);
        if (_session is not null) throw new InvalidOperationException("Cannot resize an active GLES frame.");
    }
    public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame)
    {
        Check(); ArgumentNullException.ThrowIfNull(info);
        if (!_drawing || _session is not null) throw new InvalidOperationException("Begin one session inside the current GLES frame.");
        if (!ReferenceEquals(info, Info)) throw new InvalidOperationException("Obsolete GLES surface frame.");
        _session = new(_device!.BeginDraw(info, _text, LayoutOwner));
        try { _host.DrawClientTitleBackground(_session.Context, info); return _session; }
        catch (Exception error)
        {
            var session = _session; _session = null;
            DrawingSessionCleanup.Rollback(error, session.Abort);
            throw;
        }
    }
    public void SetFrame(Rect rect) { Check(); if (_drawing) throw new InvalidOperationException("Cannot change layout during drawing."); _host.SetFrame(rect); Refresh(); }
    public void RequestFrame() { Check(); if (IsAvailable && IsVisible) _host.RequestFrame(); }
    public void CancelFrame() { Check(); _host.CancelFrame(); }
    public void RetryGpuDrawing()
    {
        Check(); if (_drawing) throw new InvalidOperationException("Cannot retry during drawing.");
        ReleaseDevice();
        if (_hdr)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(33)) throw new PlatformNotSupportedException("Android HDR requires API 33.");
            _colorMode?.Dispose(); _colorMode = null;
            try { _colorMode = AndroidHdrWindow.Acquire(); }
            catch (Exception error) { Fail(error); throw; }
        }
        _failed = false; LastError = null; Refresh(true); RequestFrame();
    }
    public void Dispose()
    {
        if (_disposed) return; Check(); if (_drawing) throw new InvalidOperationException("Cannot dispose during drawing.");
        DrawingSessionCleanup.Run(() => { if (_host is not null) { _host.StateChanged -= HostChanged; _host.Frame -= RenderNative; _host.CancelFrame(); } },
            () => { _available = _visible = false; StateChanged?.Invoke(this, EventArgs.Empty); },
            ReleaseDevice, () => _host?.Dispose(), () => { _colorMode?.Dispose(); _colorMode = null; },
            () => { if (_layoutOwner is not null) _layoutOwner.IsDisposed = true; _disposed = true; StateChanged = null; Frame = null; Exposed = null; RenderFailed = null; });
    }
}
