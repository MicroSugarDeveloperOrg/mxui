using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;

namespace MicroSugar.Mxui.Rendering.Direct2D;

/// <summary>Complete GPU DrawingScene backend on an explicit shared D3D11 device.
/// Direct COM drawing and text commands target a retained same-device texture.
/// Neither Skia nor Render3D is referenced. The caller presents output without CPU readback.</summary>
public sealed unsafe class Direct2DGpuDrawingBackend : Composition.ICompositionLayerPixels, IRenderSurfaceGpuDrawingFeature, IRenderSurfaceTextLayoutFeature, ITextLayoutProvider, Typography.IFontCoverage,
    IRenderSurfaceGraphicsDeviceFeature, IRenderSurfaceGpuFeature, ICompositionSurfaceInteropFeature, IRenderSurfaceRecoveryFeature, IDisposable
{
    private Direct3D11Device _device;
    private readonly GraphicsAdapterIdentity _adapterIdentity;
    private readonly bool _ownsDevice;
    private D2DDevice _drawingDevice;
    private readonly Action<IGpuSurfaceLease, RenderSurfaceInfo> _present;
    private readonly DrawingNativeImageCache<D2DBitmap> _imageCache = new();
    private readonly Direct2DPathCache _paths = new();
    private readonly long _maximumFrameBytes;
    public GpuColorSpace ColorSpace { get; }
    private readonly object _layoutOwner = new();
    private RenderSurfaceInfo? _info;
    private TextLayoutScope? _textScope;
    private IGpuSurfaceLease? _output;
    private D2DBitmap? _target, _repairTarget;
    private FrameSession? _active;
    private bool _validFrame, _disposed;
    public string BackendName => "Direct3D11 + Direct2D/DirectWrite (native)";
    public bool IsRecovering => false;
    public bool IsRecoveryReady => !_disposed && !_device.IsDisposed && !_device.IsDeviceLost;
    public bool RequestRecovery()
    {
        if (_disposed || !_device.CheckAccess()) throw new InvalidOperationException("Recover on the owning drawing thread.");
        if (_active is not null) throw new InvalidOperationException("End the GPU frame before recovery.");
        if (!_ownsDevice && (_device.IsDisposed || _device.IsDeviceLost)) return false;
        var next = _ownsDevice ? new Direct3D11Device(_adapterIdentity, _maximumFrameBytes) : _device;
        D2DDevice? canvas = null;
        try
        {
            canvas = CreateDrawingDevice(next);
            DrawingSessionCleanup.Run(ReleaseTarget, _paths.Dispose, _imageCache.Clear, _drawingDevice.Dispose,
                () => { if (_ownsDevice) _device.Dispose(); });
        }
        catch { canvas?.Dispose(); if (_ownsDevice) next.Dispose(); throw; }
        _device = next; _drawingDevice = canvas; _info = null; _textScope = null; return true;
    }
    public bool PreservesContents => _validFrame && _output?.IsValid == true;
    internal bool CanRepairRegions(RenderSurfaceInfo info) => info.PixelWidth > 0 && info.PixelHeight > 0 &&
        (long)info.PixelWidth * info.PixelHeight <= _maximumFrameBytes /
            (ColorSpace == GpuColorSpace.ExtendedLinearSrgb ? 16 : 8);
    public IGraphicsDevice GraphicsDevice => _device;
    public GpuBackend GpuBackend => _device.GpuBackend;
    public Guid DeviceId => _device.DeviceId;
    public long SubmittedFrames { get; private set; }
    public long FrameAllocationCount { get; private set; }
    public long PathBuildCount => _paths.BuildCount;
    public RasterPipelineMetrics Metrics { get; } = new();

    public Direct2DGpuDrawingBackend(Action<IGpuSurfaceLease, RenderSurfaceInfo> present,
        Direct3D11Device? device = null, long maximumFrameBytes = 128L * 1024 * 1024, GpuColorSpace colorSpace = GpuColorSpace.Srgb)
    {
        if (colorSpace is not (GpuColorSpace.Srgb or GpuColorSpace.ExtendedLinearSrgb)) throw new NotSupportedException("Direct2D uses sRGB or FP16 scRGB composition; HDR10 encoding belongs to its explicit presentation adapter.");
        ColorSpace = colorSpace;
        using var timing=RenderPerformanceDiagnostics.Begin("D2D.Backend.Create",nameof(Direct2DGpuDrawingBackend));
        _present = present ?? throw new ArgumentNullException(nameof(present));
        if (maximumFrameBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumFrameBytes));
        _maximumFrameBytes = maximumFrameBytes;
        _ownsDevice = device is null; _device = device ?? new(maximumFrameBytes);
        try { _device.Check(); _adapterIdentity = _device.AdapterIdentity; _drawingDevice = CreateDrawingDevice(_device); }
        catch { if (_ownsDevice) _device.Dispose(); throw; }
    }
    ITextFormatter ITextLayoutProvider.CreateTextFormatter(TextLayoutRequest paragraph) =>
        new RetainedParagraph(this, paragraph ?? throw new System.ArgumentNullException(nameof(paragraph)));

    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        Check();
        var scope = TextScope(_info ?? throw new InvalidOperationException("The text surface has no current generation."));
        var generation = _info.Generation;
        TextLayout Shape(TextLayoutRequest value) => DirectWriteTextLayout.Create(_drawingDevice, value, _layoutOwner, generation)
            .BindGeometry(scope);
        return AdvancedTextLayout.RequiresComposition(request)
            ? AdvancedTextLayout.CreateFromShaper(Shape, request) : Shape(request);
    }
    // DirectWrite's shared factory answers coverage without a drawing session.
    Typography.FontLookupStatus Typography.IFontCoverage.GetGlyph(Typography.FontDescriptor face, int codePoint, out ushort glyphIndex)
    {
        Check();
        return Typography.FontCoverageSearch.GetGlyph(face, codePoint, out glyphIndex, DirectWriteCoverage.Probe);
    }
    Typography.FontLookupStatus Typography.IFontCoverage.MatchCharacter(Typography.FontDescriptor request, int codePoint,
        out Typography.FontMatch? match, System.Globalization.CultureInfo? culture)
    {
        Check();
        return Typography.FontCoverageSearch.Match(request, codePoint, out match, culture, DirectWriteCoverage.Probe);
    }
    // Layouts from this device follow its current generation and scale, whether or not a frame is open.
    private TextLayoutScope TextScope(RenderSurfaceInfo info)
    {
        if (_textScope is { } current && current.Matches(info)) return current;
        var device = _drawingDevice;
        return _textScope = new(info, () => !_disposed && ReferenceEquals(device, _drawingDevice) ? _info : null);
    }
    public void ResizeGpuDrawing(RenderSurfaceInfo info)
    {
        Check();
        if (_active is not null) throw new InvalidOperationException("Cannot resize during a GPU frame.");
        if (info is null) throw new ArgumentNullException(nameof(info));
        if (_info is { } previous && (previous.Generation != info.Generation ||
            previous.PixelWidth != info.PixelWidth || previous.PixelHeight != info.PixelHeight ||
            previous.ScaleX != info.ScaleX || previous.ScaleY != info.ScaleY || previous.LogicalSize != info.LogicalSize))
        {
            // Extent/DPI changes replace pixel targets, not device-owned DIP text layouts.
            // Generation validation still rejects layouts from a replaced native surface.
            ReleaseTarget();
            if (previous.Generation != info.Generation) _imageCache.Clear();
        }
        _info = info;
    }
    public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame)
    {
        Check();
        if (_active is not null) throw new InvalidOperationException("GPU drawing cannot be nested.");
        ResizeGpuDrawing(info);
        if (info.PixelWidth <= 0 || info.PixelHeight <= 0) throw new InvalidOperationException("Cannot draw a zero-sized surface.");
        if (checked((long)info.PixelWidth * info.PixelHeight * (ColorSpace == GpuColorSpace.ExtendedLinearSrgb ? 8 : 4)) > _maximumFrameBytes)
            throw new InvalidOperationException("GPU 2D frame budget exceeded.");
        if (_output is not { IsValid: true })
        {
            ReleaseTarget(); _output = _device.CreateGpuSurface(info.PixelWidth, info.PixelHeight, ColorSpace == GpuColorSpace.ExtendedLinearSrgb ? GpuPixelFormat.Rgba16Float : GpuPixelFormat.Bgra8, ColorSpace);
            try
            {
                if (!_output.TryBeginWrite(out var setup)) throw new InvalidOperationException("New GPU target is busy.");
                using (setup) _target = (D2DBitmap)Import(setup!.GetResource<Direct3D11Texture>());
                FrameAllocationCount++;
            }
            catch { ReleaseTarget(); throw; }
        }
        if (!_output.TryBeginWrite(out var writing)) throw new InvalidOperationException("GPU 2D target is busy.");
        var damage = PreservesContents ? frame.Damage : null;
        // Once drawing starts, an aborted frame can no longer be treated as valid retained content.
        _validFrame = false;
        try
        {
            var repair = damage is not null && frame.DamageRegions is { Count: > 1 } regions ? regions : null;
            var target = _target!;
            if (repair is not null)
            {
                // Paint into an ordinary bitmap so text, effects and backdrop
                // reads use the same Direct2D path as a rectangular repaint.
                // Publish only the exact painted rectangles to the retained target.
                _repairTarget ??= _drawingDevice.CreateBitmap(info.PixelWidth, info.PixelHeight,
                    format: target.Format, colorSpace: target.ColorSpace);
                _repairTarget.CopyFrom(target, 0, 0, info.PixelWidth, info.PixelHeight);
                target = _repairTarget;
            }
            var session = new Direct2DDrawingSession(_drawingDevice, info, _layoutOwner, Metrics,
                _imageCache, target: target, damage: damage, canImport: CanImport,
                import: read =>
                {
                    var texture = read.GetResource<Direct3D11Texture>();
                    if (!ReferenceEquals(texture.Owner, _device) || ReferenceEquals(texture, writing!.GetResource<Direct3D11Texture>()))
                        throw new NotSupportedException("Import must use this device, not the target currently being written.");
                    return Import(texture);
                }, paths: _paths, textScope: TextScope(info));
            return _active = new(this, session, writing!, info, repair);
        }
        catch { writing!.Dispose(); throw; }
    }
    byte[]? Composition.ICompositionLayerPixels.PaintLayer(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        Check();
        if (_info is not { } current || ColorSpace != GpuColorSpace.Srgb) return null;
        using var session = new Direct2DDrawingSession(_drawingDevice, info, _layoutOwner, Metrics, _imageCache, paths: _paths, textScope: TextScope(current));
        painter(session.Context); return session.CompleteNativeDrawing().ReadPixels();
    }
    public IGpuSurfaceLease CreateGpuSurface(int pixelWidth, int pixelHeight) { Check(); return _device.CreateGpuSurface(pixelWidth, pixelHeight); }
    public bool CanImport(GpuSurfaceDescriptor descriptor) => !_disposed && (_device.CanImport(descriptor) || ColorSpace == GpuColorSpace.ExtendedLinearSrgb && _device.CanImportAdvancedColor(descriptor));

    private D2DBitmap Import(Direct3D11Texture texture) => _drawingDevice.Import(texture);
    private D2DDevice CreateDrawingDevice(Direct3D11Device device) => new(device, ColorSpace == GpuColorSpace.ExtendedLinearSrgb);
    private void Check()
    {
        _device.Check();
        if (_disposed) throw new ObjectDisposedException(nameof(Direct2DGpuDrawingBackend));
    }
    private void ReleaseTarget()
    {
        _validFrame = false;
        var scratch = _repairTarget;
        var target = _target;
        var output = _output;
        _repairTarget = null; _target = null; _output = null;
        DrawingSessionCleanup.Run(() => scratch?.Dispose(), () => target?.Dispose(), () => output?.Dispose());
    }
    public void Dispose()
    {
        if (_disposed) return;
        // A borrowed device may already have been lost or released by its owner.
        // Releasing our COM resources still belongs to this thread and must work.
        if (!_device.CheckAccess()) throw new InvalidOperationException("Release on the owning drawing thread.");
        if (_active is not null) throw new InvalidOperationException("Close the GPU frame before disposing its backend.");
        _disposed = true;
        try { DrawingSessionCleanup.Run(ReleaseTarget, _paths.Dispose, _imageCache.Dispose, _drawingDevice.Dispose); }
        finally { if (_ownsDevice) _device.Dispose(); }
    }
    private void PublishRepair(IReadOnlyList<Rect> regions, RenderSurfaceInfo info)
    {
        foreach (var clip in regions)
        {
            // The Windows paint host passes device-aligned native rectangles.
            static int Pixel(double logical, double scale, int limit)
                => (int)Math.Clamp(Math.Round(logical * scale), 0, limit);
            var left = Pixel(clip.Left, info.ScaleX, info.PixelWidth);
            var top = Pixel(clip.Top, info.ScaleY, info.PixelHeight);
            var right = Pixel(clip.Right, info.ScaleX, info.PixelWidth);
            var bottom = Pixel(clip.Bottom, info.ScaleY, info.PixelHeight);
            if (right > left && bottom > top)
                _target!.CopyFrom(_repairTarget!, left, top, right - left, bottom - top, left, top);
        }
    }

    private sealed class FrameSession(Direct2DGpuDrawingBackend owner, Direct2DDrawingSession session,
        GpuSurfaceWriteFrame writing, RenderSurfaceInfo info, IReadOnlyList<Rect>? repair) : IAbortableDrawingSession
    {
        private bool _closed;
        private readonly long _started = System.Diagnostics.Stopwatch.GetTimestamp();
        public IDrawingContext Context => !_closed ? session.Context : throw new ObjectDisposedException(nameof(FrameSession));
        public void Abort()
        {
            if (_closed) return;
            _closed = true;
            try { session.Dispose(); }
            finally
            {
                writing.Dispose(); owner._active = null; owner._validFrame = false;
                owner.Metrics.RecordRender(System.Diagnostics.Stopwatch.GetTimestamp() - _started, false);
            }
        }
        public void Dispose()
        {
            if (_closed) return;
            try
            {
                session.CompleteNativeDrawing();
                session.Dispose(); // Releases imports only AFTER the native EndDraw.
                if (repair is not null) owner.PublishRepair(repair, info);
                owner._device.CheckDeviceStatus();
                writing.Publish(); writing.Dispose();
                owner._validFrame = true;
                var submit = System.Diagnostics.Stopwatch.GetTimestamp();
                owner._present(owner._output!, info);
                owner.Metrics.RecordSubmission(System.Diagnostics.Stopwatch.GetTimestamp() - submit);
                owner.SubmittedFrames++;
            }
            catch
            {
                owner._validFrame = false;
                // EndDraw reports a removed device as a target to recreate. Record the real state for the owner.
                if (!owner._device.IsDeviceLost) try { owner._device.CheckDeviceStatus(); } catch { }
                throw;
            }
            finally
            {
                _closed = true;
                try { session.Dispose(); }
                finally
                {
                    writing.Dispose(); owner._active = null;
                    owner.Metrics.RecordRender(System.Diagnostics.Stopwatch.GetTimestamp() - _started, owner._validFrame);
                }
            }
        }
    }

}
