using System.Runtime.InteropServices;
using Microsoft.Graphics.Canvas;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using Windows.Graphics.DirectX.Direct3D11;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Win2D;

/// <summary>Complete GPU DrawingScene backend on an explicit shared D3D11 device.
/// Win2D supplies Direct2D/DirectWrite commands; output is a retained same-device texture.
/// Neither Skia nor Render3D is referenced. The caller presents output without CPU readback.</summary>
public sealed unsafe class Win2DGpuDrawingBackend : Composition.ICompositionLayerPixels, IRenderSurfaceGpuDrawingFeature, IRenderSurfaceTextLayoutFeature, ITextLayoutProvider, Typography.IFontCoverage,
    IRenderSurfaceGraphicsDeviceFeature, IRenderSurfaceGpuFeature, ICompositionSurfaceInteropFeature, IRenderSurfaceRecoveryFeature, IDisposable
{
    private Direct3D11Device _device;
    private readonly GraphicsAdapterIdentity _adapterIdentity;
    private readonly bool _ownsDevice;
    private CanvasDevice _canvasDevice;
    private readonly Action<IGpuSurfaceLease, RenderSurfaceInfo> _present;
    private readonly DrawingNativeImageCache<CanvasBitmap> _imageCache = new();
    private readonly Win2DPathCache _paths = new();
    private readonly long _maximumFrameBytes;
    private readonly object _layoutOwner = new();
    private RenderSurfaceInfo? _info;
    private TextLayoutScope? _textScope;
    private IGpuSurfaceLease? _output;
    private CanvasRenderTarget? _target;
    private FrameSession? _active;
    private bool _validFrame, _disposed;
    public string BackendName => "Direct3D11 + Direct2D/DirectWrite (Win2D)";
    public bool IsRecovering => false;
    public bool IsRecoveryReady => !_disposed && !_device.IsDisposed && !_device.IsDeviceLost;
    public bool RequestRecovery()
    {
        if (_disposed || !_device.CheckAccess()) throw new InvalidOperationException("Recover on the owning drawing thread.");
        if (_active is not null) throw new InvalidOperationException("End the GPU frame before recovery.");
        if (!_ownsDevice && (_device.IsDisposed || _device.IsDeviceLost)) return false;
        var next = _ownsDevice ? new Direct3D11Device(_adapterIdentity, _maximumFrameBytes) : _device;
        CanvasDevice? canvas = null;
        try
        {
            canvas = CreateCanvasDevice(next);
            DrawingSessionCleanup.Run(ReleaseTarget, _paths.Dispose, _imageCache.Clear, _canvasDevice.Dispose,
                () => { if (_ownsDevice) _device.Dispose(); });
        }
        catch { canvas?.Dispose(); if (_ownsDevice) next.Dispose(); throw; }
        _device = next; _canvasDevice = canvas; _info = null; _textScope = null; return true;
    }
    public bool PreservesContents => _validFrame && _output?.IsValid == true;
    public IGraphicsDevice GraphicsDevice => _device;
    /// <summary>Borrowed native device for platform-specific composition layers. Never
    /// close or retain beyond this backend; all commands use this same ordered D3D device.</summary>
    public CanvasDevice NativeDrawingDevice { get { Check(); return _canvasDevice; } }
    public GpuBackend GpuBackend => _device.GpuBackend;
    public Guid DeviceId => _device.DeviceId;
    public long SubmittedFrames { get; private set; }
    public long FrameAllocationCount { get; private set; }
    public long PathBuildCount => _paths.BuildCount;
    public RasterPipelineMetrics Metrics { get; } = new();

    public Win2DGpuDrawingBackend(Action<IGpuSurfaceLease, RenderSurfaceInfo> present,
        Direct3D11Device? device = null, long maximumFrameBytes = 128L * 1024 * 1024)
    {
        _present = present ?? throw new ArgumentNullException(nameof(present));
        if (maximumFrameBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumFrameBytes));
        _maximumFrameBytes = maximumFrameBytes;
        _ownsDevice = device is null; _device = device ?? new();
        try { _device.Check(); _adapterIdentity = _device.AdapterIdentity; _canvasDevice = CreateCanvasDevice(_device); }
        catch { if (_ownsDevice) _device.Dispose(); throw; }
    }
    /// <summary>Native XAML/composition presentation, on the exact shared device. The target
    /// is borrowed only for the callback; it must not be closed or retained by the presenter.</summary>
    /// <summary>Start loading the registry's embedded font files and DirectWrite fallback for this backend's text on a
    /// worker thread. Returns at once; the first layout loads, or waits for, only a face that is not ready yet.</summary>
    public static void BeginFontPrewarm(MicroSugar.Mxui.Typography.FontRegistry registry)
    {
        if (registry is null) throw new ArgumentNullException(nameof(registry));
        if (!registry.IsSealed) return;
        _ = Task.Run(() =>
        {
            try { Win2DFonts.Prewarm(registry); }
            catch (Exception) { /* Best effort: the first layout resolves fonts on its own. */ }
        });
    }

    public static Win2DGpuDrawingBackend CreateForCanvasPresentation(
        Action<CanvasRenderTarget, RenderSurfaceInfo> present, Direct3D11Device? device = null,
        long maximumFrameBytes = 128L * 1024 * 1024)
    {
        if (present is null) throw new ArgumentNullException(nameof(present));
        Win2DGpuDrawingBackend? backend = null;
        return backend = new((_, info) => present(backend!._target!, info), device, maximumFrameBytes);
    }
    ITextFormatter ITextLayoutProvider.CreateTextFormatter(TextLayoutRequest paragraph) =>
        new RetainedParagraph(this, paragraph ?? throw new System.ArgumentNullException(nameof(paragraph)));

    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        Check();
        var scope = TextScope(_info ?? throw new InvalidOperationException("The text surface has no current generation."));
        var generation = _info.Generation;
        TextLayout Shape(TextLayoutRequest value) => WinUITextLayout.Create(_canvasDevice, value, _layoutOwner, generation)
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
        var device = _canvasDevice;
        return _textScope = new(info, () => !_disposed && ReferenceEquals(device, _canvasDevice) ? _info : null);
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
        if (checked((long)info.PixelWidth * info.PixelHeight * 4) > _maximumFrameBytes)
            throw new InvalidOperationException("GPU 2D frame budget exceeded.");
        if (_output is not { IsValid: true })
        {
            ReleaseTarget(); _output = _device.CreateGpuSurface(info.PixelWidth, info.PixelHeight);
            try
            {
                if (!_output.TryBeginWrite(out var setup)) throw new InvalidOperationException("New GPU target is busy.");
                using (setup) _target = (CanvasRenderTarget)Import(setup!.GetResource<Direct3D11Texture>());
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
            var session = new Win2DRasterDrawingSession(_canvasDevice, info, _layoutOwner, Metrics,
                _imageCache, target: _target, damage: damage, canImport: _device.CanImport,
                import: read =>
                {
                    var texture = read.GetResource<Direct3D11Texture>();
                    if (!ReferenceEquals(texture.Owner, _device) || ReferenceEquals(texture, writing!.GetResource<Direct3D11Texture>()))
                        throw new NotSupportedException("Import must use this device, not the target currently being written.");
                    return Import(texture);
                }, paths: _paths, textScope: TextScope(info));
            return _active = new(this, session, writing!, info);
        }
        catch { writing!.Dispose(); throw; }
    }
    byte[]? Composition.ICompositionLayerPixels.PaintLayer(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        Check();
        if (_info is not { } current) return null;
        using var session = new Win2DRasterDrawingSession(_canvasDevice, info, _layoutOwner, Metrics, _imageCache, paths: _paths, textScope: TextScope(current));
        painter(session.Context); return session.CompleteCanvas().GetPixelBytes();
    }
    public IGpuSurfaceLease CreateGpuSurface(int pixelWidth, int pixelHeight) { Check(); return _device.CreateGpuSurface(pixelWidth, pixelHeight); }
    public bool CanImport(GpuSurfaceDescriptor descriptor) => !_disposed && _device.CanImport(descriptor);

    private CanvasBitmap Import(Direct3D11Texture texture)
    {
        nint dxgi = 0, native = 0;
        try
        {
            dxgi = QI(texture.Native, SurfaceId);
            HR(CreateDirect3D11SurfaceFromDXGISurface(dxgi, &native));
            using var surface = WinRT.MarshalInterface<IDirect3DSurface>.FromAbi(native);
            return CanvasBitmap.CreateFromDirect3D11Surface(_canvasDevice, surface, 96, CanvasAlphaMode.Premultiplied);
        }
        finally { Release(ref native); Release(ref dxgi); }
    }
    private static CanvasDevice CreateCanvasDevice(Direct3D11Device device)
    {
        nint dxgi = 0, native = 0;
        try
        {
            dxgi = QI(device.Device, new("54ec77fa-1377-44e6-8c32-88fd5f44c84c"));
            HR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, &native));
            using var projected = WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(native);
            return CanvasDevice.CreateFromDirect3D11Device(projected);
        }
        finally { Release(ref native); Release(ref dxgi); }
    }
    private void Check()
    {
        _device.Check();
        if (_disposed) throw new ObjectDisposedException(nameof(Win2DGpuDrawingBackend));
    }
    private void ReleaseTarget()
    {
        _validFrame = false;
        try { _target?.Dispose(); }
        finally { _target = null; _output?.Dispose(); _output = null; }
    }
    public void Dispose()
    {
        if (_disposed) return;
        // A borrowed device may already have been lost or released by its owner.
        // Releasing our COM resources still belongs to this thread and must work.
        if (!_device.CheckAccess()) throw new InvalidOperationException("Release on the owning drawing thread.");
        if (_active is not null) throw new InvalidOperationException("Close the GPU frame before disposing its backend.");
        _disposed = true;
        try { DrawingSessionCleanup.Run(ReleaseTarget, _paths.Dispose, _imageCache.Dispose, _canvasDevice.Dispose); }
        finally { if (_ownsDevice) _device.Dispose(); }
    }
    private sealed class FrameSession(Win2DGpuDrawingBackend owner, Win2DRasterDrawingSession session,
        GpuSurfaceWriteFrame writing, RenderSurfaceInfo info) : IAbortableDrawingSession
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
                session.CompleteCanvas();
                session.Dispose(); // Releases imports only AFTER the native EndDraw.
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
    [DllImport("d3d11.dll", ExactSpelling = true)] private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi, nint* device);
    [DllImport("d3d11.dll", ExactSpelling = true)] private static extern int CreateDirect3D11SurfaceFromDXGISurface(nint dxgi, nint* surface);
}
