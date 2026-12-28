using MicroSugar.Mxui.Rendering.Composition;
using Microsoft.Graphics.Canvas;
using MicroSugar.Mxui.Rendering.Win2D;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using System.Diagnostics;

namespace MicroSugar.Mxui.WinUI.Rendering;

/// <summary>Native WinUI Win2D raster path for drawing and whole-subtree effects.</summary>
public sealed partial class Win2DRasterRenderer : IRenderSurfaceRenderer
{
    private readonly IRenderSurfaceRenderer _inner;
    private readonly long _maximumFrameBytes;
    private readonly bool _requireGpuPresentation;
    private RasterSurface? _surface;

    /// <summary>Stage timings since this renderer was created. Native effects may execute during readback.</summary>
    public RasterPipelineMetrics Metrics { get; } = new();

    public Win2DRasterRenderer(IRenderSurfaceRenderer inner, long maximumFrameBytes = 256L * 1024 * 1024)
        : this(inner, maximumFrameBytes, false) { }

    public Win2DRasterRenderer(IRenderSurfaceRenderer inner, long maximumFrameBytes, bool requireGpuPresentation)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        if (maximumFrameBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumFrameBytes));
        _maximumFrameBytes = maximumFrameBytes;
        _requireGpuPresentation = requireGpuPresentation;
    }

    public void Attach(IRenderSurface surface)
    {
        if (surface is null) throw new ArgumentNullException(nameof(surface));
        if (_surface is not null) throw new InvalidOperationException("Renderer is already attached.");
        var hostDrawing = surface.GetFeature<IDrawingSurfaceFeature>()
            ?? throw new NotSupportedException("Host surface does not provide a drawing feature.");
        var direct = surface.GetFeature<IWinUICanvasPresentationFeature>();
        if (_requireGpuPresentation && direct is null)
            throw new NotSupportedException("GPU 2D requires native Win2D presentation; CPU snapshot fallback is disabled.");
        var adaptiveHost = !_requireGpuPresentation && ReferenceEquals(direct, surface) ? surface as WinUIRenderSurfaceHost : null;
        var adapted = new RasterSurface(surface, hostDrawing, _maximumFrameBytes, Metrics, adaptiveHost);
        try { _inner.Attach(adapted); _surface = adapted; }
        catch { adapted.Dispose(); throw; }
    }

    public void Resize(RenderSurfaceInfo info)
    {
        if (_surface is null) throw new InvalidOperationException("Renderer is not attached.");
        _surface.InfoOverride = info;
        _inner.Resize(info);
    }

    public void Render(RenderFrame frame)
    {
        var surface = _surface ?? throw new InvalidOperationException("Renderer is not attached.");
        var start = Stopwatch.GetTimestamp();
        var completed = false;
        try
        {
            surface.SetDamage(frame.Damage);
            try { _inner.Render(frame); }
            catch (Exception error) when (surface.IsDeviceLost(error))
            {
                // A scene may retain layouts created on the lost device. Detach first so it
                // releases those resources, then attach the same logical scene to a fresh
                // device and retry this frame once. A second failure flows to RenderFailed.
                try
                {
                    _inner.Detach();
                    surface.ReplaceDevice();
                    _inner.Attach(surface);
                    _inner.Resize(surface.Info);
                    _inner.Render(new RenderFrame(frame.Number, frame.Timestamp, frame.Delta, null, frame.DisplayTiming));
                }
                catch (Exception recoveryError)
                {
                    // Retry is no longer safe after any failed recovery stage. Leave this
                    // wrapper detached even for direct users without a surface controller.
                    _surface = null;
                    DrawingSessionCleanup.Rollback(
                        new AggregateException("Win2D device recovery failed.", error, recoveryError),
                        _inner.Detach, surface.Dispose);
                    throw;
                }
            }
            completed = true;
        }
        finally { Metrics.RecordRender(Stopwatch.GetTimestamp() - start, completed); }
    }

    public void Detach()
    {
        var surface = _surface;
        if (surface is null) return;
        try { _inner.Detach(); }
        finally { _surface = null; surface.Dispose(); }
    }

    private sealed partial class RasterSurface : ICompositionLayerPixels, IRenderSurface, IDrawingSurfaceFeature, IRenderSurfaceDamageFeature, IRenderSurfaceTextLayoutFeature, ITextLayoutProvider,
        MicroSugar.Mxui.Typography.IFontCoverageSource, IDisposable
    {
        private readonly IRenderSurface _host;
        private readonly IDrawingSurfaceFeature _hostDrawing;
        private readonly long _maximumFrameBytes;
        private readonly RasterPipelineMetrics _metrics;
        private readonly WinUIRenderSurfaceHost? _retainedHost;
        private CanvasDevice _device = new();
        private readonly WinUITextLayout.FormatPool _measurementFormats = new();
        private FontRegistry? _measurementRegistry;
        private CanvasRenderTarget? _frameTarget;
        private Rect? _damage;
        private bool _targetPresented;
        private void ReleaseFrameTarget()
        {
            _targetPresented = false;
            _damage = null;
            _frameTarget?.Dispose();
            _frameTarget = null;
        }
        private object _layoutOwner = new();
        private readonly DrawingNativeImageCache<CanvasBitmap> _imageCache = new();
        private readonly Win2DPathCache _paths = new();
        private RenderSurfaceInfo? _infoOverride;
        public RenderSurfaceInfo? InfoOverride
        {
            get => _infoOverride;
            set
            {
                if (_infoOverride is not null && value is not null &&
                    (_infoOverride.Generation != value.Generation || _infoOverride.PixelWidth != value.PixelWidth ||
                     _infoOverride.PixelHeight != value.PixelHeight || _infoOverride.ScaleX != value.ScaleX || _infoOverride.ScaleY != value.ScaleY))
                { ReleaseFrameTarget(); ReleaseGpuSurfaces(); }
                _infoOverride = value;
            }
        }
        public RasterSurface(IRenderSurface host, IDrawingSurfaceFeature hostDrawing,
            long maximumFrameBytes, RasterPipelineMetrics metrics, WinUIRenderSurfaceHost? retainedHost)
        {
            _host = host; _hostDrawing = hostDrawing; _maximumFrameBytes = maximumFrameBytes; _metrics = metrics;
            _retainedHost = retainedHost;
            if (retainedHost is not null) { retainedHost.CanvasDamage = this; retainedHost.LayerPixels = this; }
        }

        public void SetDamage(Rect? logicalBounds) => _damage = logicalBounds;
        public bool IsAvailable => _host.IsAvailable;
        public RenderSurfaceInfo Info => InfoOverride ?? _host.Info;
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
            => typeof(TFeature) == typeof(IDrawingSurfaceFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextLayoutFeature)
                ? (TFeature)(object)this : typeof(TFeature) == typeof(IRenderSurfaceCompositionFeature)
                    ? (TFeature)(object)new SharedSurfaceCompositionFeature(this, "WinUI Win2D / GPU-side presentation",
                        _host.GetFeature<IWinUICanvasPresentationFeature>() is not null, gpuSurfaceImport: true)
                    : typeof(TFeature) == typeof(IRenderSurfaceGpuFeature) || typeof(TFeature) == typeof(ICompositionSurfaceInteropFeature)
                        ? this as TFeature : _host.GetFeature<TFeature>();
        ITextFormatter ITextLayoutProvider.CreateTextFormatter(TextLayoutRequest paragraph) =>
            new RetainedParagraph(this, paragraph ?? throw new System.ArgumentNullException(nameof(paragraph)));

        MicroSugar.Mxui.Typography.IFontCoverage MicroSugar.Mxui.Typography.IFontCoverageSource.FontCoverage
            => WinUIRenderSurfaceHost.DetachedCoverage;
        private TextLayoutScope? _textScope;
        private object? _textScopeOwner;
        // Shared by layouts created inside and outside a frame. Replacing the device replaces the layout owner.
        private TextLayoutScope TextScope(RenderSurfaceInfo info)
        {
            var owner = _layoutOwner;
            if (_textScope is { } current && ReferenceEquals(owner, _textScopeOwner) && current.Matches(info)) return current;
            _textScopeOwner = owner;
            return _textScope = new(info, () => ReferenceEquals(owner, _layoutOwner) ? Info : null);
        }

        public TextLayout CreateTextLayout(TextLayoutRequest request)
        {
            var info = Info;
            var generation = info.Generation;
            var scope = TextScope(info);
            var registry = FontRegistry.Current;
            if (!ReferenceEquals(registry, _measurementRegistry))
            {
                _measurementFormats.Dispose();
                _measurementRegistry = registry;
            }
            // Synchronous layout runs outside drawing sessions. Reuse their bounded
            // format pool so an embedded font's file URI is resolved once per format.
            var formats = registry.IsSealed ? _measurementFormats : null;
            TextLayout Shape(TextLayoutRequest value) => WinUITextLayout.Create(_device, value, _layoutOwner, generation, formats)
                .BindGeometry(scope);
            return AdvancedTextLayout.RequiresComposition(request)
                ? AdvancedTextLayout.CreateFromShaper(Shape, request) : Shape(request);
        }
        public IDrawingSession BeginDraw()
        {
            var info = Info;
            if (info.PixelWidth <= 0 || info.PixelHeight <= 0)
                throw new InvalidOperationException("A zero-sized surface cannot begin drawing.");
            long bytes;
            try { bytes = checked((long)info.PixelWidth * info.PixelHeight * 4); }
            catch (OverflowException) { throw new InvalidOperationException("Raster frame budget exceeded."); }
            if (bytes > _maximumFrameBytes) throw new InvalidOperationException("Raster frame budget exceeded.");
            _frameTarget ??= new CanvasRenderTarget(_device, info.PixelWidth, info.PixelHeight, 96,
                Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized, CanvasAlphaMode.Premultiplied);
            var pixels = _targetPresented && _retainedHost?.CanUpdateCanvas(_device, info) == true
                ? GetUpdatePixels(_damage, info) : null;
            Rect? repaint = pixels is { } region
                ? new Rect(region.X / info.ScaleX, region.Y / info.ScaleY, region.Width / info.ScaleX, region.Height / info.ScaleY)
                : null;
            _targetPresented = false;
            return new PresentingSession(new Win2DRasterDrawingSession(_device, info, _layoutOwner, _metrics, _imageCache,
                    _gpuDeviceId, target: _frameTarget, damage: repaint, paths: _paths, textScope: TextScope(info)),
                _hostDrawing, info, _metrics, _host.GetFeature<IWinUICanvasPresentationFeature>(),
                _retainedHost, pixels, repaint, OnPresented);
        }

        public byte[]? PaintLayer(RenderSurfaceInfo info, Action<IDrawingContext> painter)
        {
            using var session = new Win2DRasterDrawingSession(_device, info, _layoutOwner, _metrics, _imageCache, _gpuDeviceId, paths: _paths, textScope: TextScope(Info));
            painter(session.Context); return session.CompleteCanvas().GetPixelBytes();
        }

        private static Windows.Foundation.Rect? GetUpdatePixels(Rect? requested, RenderSurfaceInfo info)
        {
            if (requested is not { IsEmpty: false } r || !double.IsFinite(r.Left) || !double.IsFinite(r.Right) ||
                !double.IsFinite(r.Top) || !double.IsFinite(r.Bottom))
                return null;
            var left = Math.Clamp(Math.Floor(r.Left * info.ScaleX), 0, info.PixelWidth);
            var top = Math.Clamp(Math.Floor(r.Top * info.ScaleY), 0, info.PixelHeight);
            var right = Math.Clamp(Math.Ceiling(r.Right * info.ScaleX), 0, info.PixelWidth);
            var bottom = Math.Clamp(Math.Ceiling(r.Bottom * info.ScaleY), 0, info.PixelHeight);
            if (left >= right || top >= bottom ||
                (left == 0 && top == 0 && right == info.PixelWidth && bottom == info.PixelHeight))
                return null;
            return new Windows.Foundation.Rect(left, top, right - left, bottom - top);
        }

        private void OnPresented() => _targetPresented = true;

        public bool IsDeviceLost(Exception error)
        {
            if (error is AggregateException aggregate)
                return aggregate.Flatten().InnerExceptions.Any(IsDeviceLost);
            return _device.IsDeviceLost(error.HResult);
        }

        public void ReplaceDevice()
        {
            _measurementFormats.Dispose();
            _paths.Dispose();
            ReleaseFrameTarget();
            ReleaseGpuSurfaces();
            var replacement = new CanvasDevice();
            try { _imageCache.Clear(); }
            catch { replacement.Dispose(); throw; }
            var previous = _device;
            _device = replacement;
            _gpuDeviceId = Guid.NewGuid();
            _layoutOwner = new object();
            previous.Dispose();
        }
        public void Dispose()
        {
            if (_retainedHost is not null && ReferenceEquals(_retainedHost.CanvasDamage, this))
                _retainedHost.CanvasDamage = null;
            if (_retainedHost is not null && ReferenceEquals(_retainedHost.LayerPixels, this)) _retainedHost.LayerPixels = null;
            _layoutOwner = new object();
            DrawingSessionCleanup.Run(ReleaseFrameTarget, DisposeGpuResources, _paths.Dispose, _measurementFormats.Dispose, _imageCache.Dispose, _device.Dispose);
        }
    }

    private sealed class PresentingSession(Win2DRasterDrawingSession raster,
        IDrawingSurfaceFeature hostDrawing, RenderSurfaceInfo info,
        RasterPipelineMetrics metrics, IWinUICanvasPresentationFeature? direct,
        WinUIRenderSurfaceHost? retainedHost, Windows.Foundation.Rect? pixels, Rect? repaint,
        Action presented) : IAbortableDrawingSession, IDrawingSessionDamage
    {
        private bool _disposed;
        public IDrawingContext Context => raster.Context;
        public Rect? RepaintBounds => repaint;
        public void Abort()
        {
            if (_disposed) return;
            _disposed = true;
            raster.Dispose();
        }
        public void Dispose()
        {
            if (_disposed) return;
            if (direct is not null)
            {
                var start = Stopwatch.GetTimestamp();
                try
                {
                    var target = raster.CompleteCanvas();
                    if (retainedHost is not null && pixels is { } region)
                        retainedHost.UpdateCanvas(target, info, region);
                    else
                        direct.PresentCanvas(target, info);
                    presented();
                }
                finally { _disposed = true; raster.Dispose(); }
                metrics.RecordSubmission(Stopwatch.GetTimestamp() - start);
                return;
            }
            DrawingImage image;
            var snapshotStart = Stopwatch.GetTimestamp();
            try { image = raster.Snapshot(); }
            catch (Exception error)
            {
                DrawingSessionCleanup.Rollback(error, Abort);
                throw;
            }
            metrics.RecordSnapshot(Stopwatch.GetTimestamp() - snapshotStart,
                raster.ReadbackTicks, raster.PixelConversionTicks);
            _disposed = true;
            raster.Dispose();
            var submissionStart = Stopwatch.GetTimestamp();
            using (var submission = hostDrawing.BeginDraw())
            {
                if (submission.Context is not IImageDrawingContext images)
                    throw new NotSupportedException("Host drawing backend cannot present an RGBA image.");
                images.DrawImage(image, new Rect(0, 0, info.PixelWidth, info.PixelHeight),
                    new Rect(0, 0, info.LogicalSize.Width, info.LogicalSize.Height));
            }
            metrics.RecordSubmission(Stopwatch.GetTimestamp() - submissionStart);
        }
    }
}

/// <summary>WinUI-only explicit adapter. DrawingContentView also selects it by default when the
/// WinUI host provides its platform renderer feature and the application specifies no decorator.</summary>
public static class Win2DRenderExtensions
{
    /// <summary>Explicit whole-control-tree GPU path, without per-frame CPU readback fallback.</summary>
    public static IRenderSurfaceRenderer UseWin2DGpu2DRender(this IRenderSurfaceRenderer renderer,
        long maximumFrameBytes = 256L * 1024 * 1024)
        => new Win2DRasterRenderer(renderer, maximumFrameBytes, true);
    public static IRenderSurfaceRenderer UseWin2DRender(this IRenderSurfaceRenderer renderer,
        long maximumFrameBytes = 256L * 1024 * 1024)
        => new Win2DRasterRenderer(renderer, maximumFrameBytes);
}
