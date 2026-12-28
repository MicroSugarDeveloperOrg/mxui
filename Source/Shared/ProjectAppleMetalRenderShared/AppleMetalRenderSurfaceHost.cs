using MicroSugar.Mxui.Typography;
using MetalKit;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Metal;
using MicroSugar.Mxui.Rendering.Composition;

#if MXUI_METAL_IOS
namespace MicroSugar.Mxui.iOS.Rendering.Metal;
#else
namespace MicroSugar.Mxui.macOS.Rendering.Metal;
#endif

/// <summary>Explicit Metal 2D host. Reuses the software host's input/IME and
/// accessibility without enabling its bitmap drawing. Owns MTKView and GPU
/// resources; the native view supplies the device and drawable lifetime.</summary>
public sealed partial class AppleMetalRenderSurfaceHost : IRenderSurfaceHost, IFontCoverageSource, IDetachedLayoutSource, IRenderSurfaceTextLayoutFeature, IRenderSurface,
    IRenderSurfaceGpuDrawingFeature, IRenderSurfaceExposeHost, IDeferredGpuSurfaceInteropFeature, IRenderSurfaceResourceRecoveryFeature, IRenderSurfaceFailureFeature
{
    public bool IsRecovering => false;
    public bool IsRecoveryReady => !_disposed && !_failed;
    public bool RequestRecovery() { RetryGpuDrawing(); return IsRecoveryReady; }
    private readonly int _thread = Environment.CurrentManagedThreadId;
    IFontCoverage IFontCoverageSource.FontCoverage => AppleTextLayout.Coverage;
    private readonly object _layoutOwner;

    /// <summary>Creates a Core Text glyph rasterizer and its layout identity. Return null from
    /// <paramref name="current"/> after the surface retires. Use the same identity for shaping and drawing.</summary>
    public static IDrawingGlyphRasterizer CreateGlyphRasterizer(Func<RenderSurfaceInfo?> current, out object owner)
    {
        owner = new AppleTextLayout.SurfaceOwner(current ?? throw new ArgumentNullException(nameof(current)));
        return new AppleMetalGlyphRasterizer();
    }
    private readonly long _budget;
    private readonly bool _extendedColor;
    private IRenderSurfaceHost _host = null!;
    private MTKView? _view;
    private ViewDelegate? _delegate;
    private MetalDrawingBackend? _device;
    private readonly IDrawingGlyphRasterizer _text;
    private IDrawingSession? _session;
    private bool _disposed, _drawing, _failed, _available, _visible;
    private readonly RenderSurfaceResourceState _surfaceState = new();
    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; private set; } = null!;
    public RenderSurfaceInfo Info => _surfaceState.Info;
    public bool IsAvailable => !_disposed && !_failed && _available;
    public bool IsVisible => !_disposed && _visible;
    public bool PreservesContents => false;
    public string BackendName => "MTKView / native Metal GPU 2D";
    public Exception? LastError { get; private set; }
    public long SubmittedFrames => _device?.SubmittedFrames ?? 0;
    public long DrawCalls => _device?.DrawCalls ?? 0;
    public long TextureBytes => _device?.TextureBytes ?? 0;
    public event EventHandler? StateChanged;
    public event EventHandler? Frame;
    public event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;
    public event Action<Exception>? RenderFailed;
    private sealed class ViewDelegate(AppleMetalRenderSurfaceHost owner) : MTKViewDelegate
    {
        public override void Draw(MTKView view) => owner.RenderNative();
        public override void DrawableSizeWillChange(MTKView view, CoreGraphics.CGSize size) { }
    }
    public AppleMetalRenderSurfaceHost(long maximumTextureBytes = 64 * 1024 * 1024, GpuColorSpace colorSpace = GpuColorSpace.Srgb)
    {
        if (colorSpace is not (GpuColorSpace.Srgb or GpuColorSpace.ExtendedLinearSrgb)) throw new NotSupportedException("Native Metal uses SDR sRGB or FP16 extended-linear sRGB output.");
        _text = CreateGlyphRasterizer(() => _disposed ? null : Info, out _layoutOwner);
        _extendedColor = colorSpace == GpuColorSpace.ExtendedLinearSrgb;
        if (maximumTextureBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumTextureBytes));
        _budget = maximumTextureBytes;
        try { InitializeNative(); ConfigureColor(); _host.StateChanged += HostChanged; Refresh(); }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, Dispose); throw; }
    }
    private void Check()
    {
        if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Use the Metal host on its UI thread.");
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
    private static readonly GlassSnapshotFeature GlassBackdrop = new(new AppleDrawingSnapshotBackend());
    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
    {
        if (typeof(TFeature) == typeof(GlassSnapshotFeature)) return GlassBackdrop as TFeature;
        Check(); if (this is TFeature feature) return feature;
        if (typeof(TFeature) == typeof(AtomicScenePresentation)) return (_atomic ??= new() { CheckHost = CompositionBlock }) as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionActivationFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionTreeFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionContentFeature) ||
            typeof(TFeature) == typeof(IRenderSurfacePresentationObserverFeature))
        {
            if (_extendedColor || _view?.Layer is not CoreAnimation.CAMetalLayer parent) return null;
            return (_composition ??= new(this, parent, Capture, Dispatch)) as TFeature;
        }
        if (typeof(TFeature) == typeof(IRenderSurfaceInputFeature) || typeof(TFeature) == typeof(IRenderSurfaceDirectInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTextInputFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputKeyboardFeature) || typeof(TFeature) == typeof(IRenderSurfaceCursorFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceSemanticFeature) || typeof(TFeature) == typeof(IRenderSurfaceNativeOverlayFeature)) return _host.Surface.GetFeature<TFeature>();
        return _device as TFeature;
    }
    private void HostChanged(object? sender, EventArgs args) => Refresh();
    private void Refresh(bool invalidate = false)
    {
        if (_disposed || _host is null || _view is null) return;
        LayoutNative(); var next = _host.Surface.Info;
        var available = _host.Surface.IsAvailable && _view.Device is not null;
        var visible = _host.IsVisible;
        var changed = _surfaceState.Update(next, available, invalidate);
        if (changed) _view.DrawableSize = new(next.PixelWidth, next.PixelHeight);
        var visibility = _visible != visible; _available = available; _visible = visible;
        if (changed || visibility) StateChanged?.Invoke(this, EventArgs.Empty);
    }
    private void Dispatch(Action action)
    {
        // Completion handlers may arrive on a driver thread, including after detach.
        _view?.BeginInvokeOnMainThread(() => { try { action(); } catch (Exception error) { Fail(error); } });
    }
    private void Wake() { if (!_disposed && !_failed && IsAvailable && IsVisible) QueueNative(); }
    private void Fail(Exception error)
    {
        if (_disposed || _failed) return;
        _failed = true; LastError = error; _device?.Dispose(); _device = null;
        Console.Error.WriteLine("Metal GPU 2D: " + error);
        try { RenderFailed?.Invoke(error); } catch (Exception e) { Console.Error.WriteLine(e); }
        try { StateChanged?.Invoke(this, EventArgs.Empty); } catch (Exception e) { Console.Error.WriteLine(e); }
    }
#if MXUI_METAL_IOS
    private CoreAnimation.CADisplayLink? _compositionTick;
    private bool _repeat;
    private void EndCompositionTick()
    {
        _compositionTick?.Invalidate();
        _compositionTick?.Dispose();
        _compositionTick = null;
        if (_repeat) { _repeat = false; Wake(); }
    }
#endif
    private void RenderNative()
    {
        if (_disposed || _drawing || _failed) return;
        try
        {
#if MXUI_METAL_IOS
            // Coalesce repeated MTKView callbacks until UIKit can commit the current transaction.
            if (_compositionTick != null) { _repeat = true; return; }
            if (_composition?.HasLayers == true || _cover != null)
            {
                _compositionTick = CoreAnimation.CADisplayLink.Create(EndCompositionTick);
                _compositionTick.AddToRunLoop(Foundation.NSRunLoop.Main, Foundation.NSRunLoopMode.Common);
            }
#endif
            Refresh(); if (!IsAvailable || !IsVisible || Info.PixelWidth <= 0 || Info.PixelHeight <= 0) return;
            if (!ValidateColorDisplay()) return;
            _device ??= new(_view!.Device!, _budget, Dispatch, Wake, Fail, _extendedColor);
            using var frame = _device.Acquire(_view!); if (frame is null) return;
            _drawing = true;
            try
            {
                if (_composition?.HasLayers == true || _cover is not null) DrawComposed(frame);
                else
                {
                    Exposed?.Invoke(this, new RenderSurfaceExposeEventArgs()); Frame?.Invoke(this, EventArgs.Empty);
                    _session?.Dispose(); frame.Commit();
                }
                FlushNativeSemantics();
            }
            catch
            {
                // A handler can throw after it has disposed its session. The frame
                // still belongs to this callback and must remain uncommitted.
                frame.Publication.Abort(); (_session as IAbortableDrawingSession)?.Abort(); throw;
            }
            finally { _session = null; _drawing = false; }
        }
        catch (Exception error) { Fail(error); }
    }
    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        Check();
        var generation = Info.Generation;
        TextLayout Shape(TextLayoutRequest value) => _text!.Create(value, _layoutOwner, generation);
        return AdvancedTextLayout.RequiresComposition(request)
            ? AdvancedTextLayout.CreateFromShaper(Shape, request) : Shape(request);
    }
    public void ResizeGpuDrawing(RenderSurfaceInfo info)
    {
        Check(); ArgumentNullException.ThrowIfNull(info);
        if (_device?.Active is not null) throw new InvalidOperationException("Cannot resize an active Metal session.");
        // Native expose may synchronize the renderer before BeginGpuDraw inside
        // this callback. Texture allocation is deferred until the session starts.
    }
    public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame)
    {
        Check(); ArgumentNullException.ThrowIfNull(info);
        if (!_drawing || _session is not null) throw new InvalidOperationException("Begin one session inside the current MTKView callback.");
        if (!ReferenceEquals(info, Info)) throw new InvalidOperationException("Obsolete Metal surface frame.");
        return _session = _device!.BeginDraw(info, _text, _layoutOwner);
    }
    public void SetFrame(Rect rect) { Check(); if (_drawing) throw new InvalidOperationException("Cannot change layout during drawing."); _host.SetFrame(rect); Refresh(); }
    public void RequestFrame() { Check(); Wake(); }
    public void CancelFrame() { Check(); /* Native invalidation is owned by MTKView; paused mode has no idle loop. */ }
    public void RetryGpuDrawing()
    {
        Check(); if (_drawing) throw new InvalidOperationException("Cannot retry during drawing.");
        DropBody(); _device?.Dispose(); _device = null; _failed = false; LastError = null; Refresh(true); Wake();
    }
    public void Dispose()
    {
        if (_disposed) return; Check(); if (_drawing) throw new InvalidOperationException("Cannot dispose during drawing.");
#if MXUI_METAL_IOS
        _repeat = false;
        EndCompositionTick();
#endif
        DrawingSessionCleanup.Run(() => { if (_host is not null) _host.StateChanged -= HostChanged; },
            () => _composition?.Dispose(), DropBody, () => _device?.Dispose(), () => { if (_view is not null) _view.Delegate = null; },
            () => _view?.RemoveFromSuperview(), () => _view?.Dispose(), () => _delegate?.Dispose(), () => _host?.Dispose(),
            () => { _disposed = true; _view = null; _device = null; StateChanged = null; Frame = null; Exposed = null; RenderFailed = null; });
    }
}
