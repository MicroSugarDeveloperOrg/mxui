using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering.Direct3D11;

/// <summary>Engine-free same-device texture example. Can be composed by GPU DrawingScene
/// without referencing Render3D, shaders or Skia. Static content is submitted only when invalidated.</summary>
public sealed class Direct2DGpuDiagnosticProducer : IGpuSurfaceProducer
{
    private Direct3D11Device? _device;
    private Direct2DTextureContext? _context;
    private Direct2DTextureContext.Target? _target;
    private IGpuSurfaceLease? _surface;
    private RenderSurfaceInfo? _info;
    private bool _dirty, _disposed;
    public long SubmittedFrames { get; private set; }
    public void Attach(IRenderSurfaceGpuFeature device)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(Direct2DGpuDiagnosticProducer));
        if (_device is not null) throw new InvalidOperationException("Producer is already attached.");
        var actual = device as Direct3D11Device ?? (device as IRenderSurfaceGraphicsDeviceFeature)?.GraphicsDevice as Direct3D11Device
            ?? throw new NotSupportedException("This producer requires the actual shared D3D11 device.");
        actual.Check();
        var context = new Direct2DTextureContext(actual);
        _device = actual; _context = context; _dirty = true;
    }
    public void Resize(RenderSurfaceInfo info)
    {
        Check();
        if (info is null) throw new ArgumentNullException(nameof(info));
        if (_info is null || _info.PixelWidth != info.PixelWidth || _info.PixelHeight != info.PixelHeight || _info.Generation != info.Generation)
        { ReleaseTarget(); _dirty = true; }
        _info = info;
    }
    public IGpuSurfaceLease? Render(RenderFrame frame)
    {
        Check(); var info = _info ?? throw new InvalidOperationException("Resize before drawing.");
        if (info.PixelWidth == 0 || info.PixelHeight == 0) return null;
        if (_surface is not { IsValid: true })
        {
            ReleaseTarget(); _surface = _device!.CreateGpuSurface(info.PixelWidth, info.PixelHeight); _dirty = true;
            try
            {
                if (!_surface.TryBeginWrite(out var setup)) throw new InvalidOperationException("New diagnostic texture is busy.");
                using (setup) _target = _context!.CreateTarget(setup!);
            }
            catch { ReleaseTarget(); throw; }
        }
        if (!_dirty || !_surface.TryBeginWrite(out var writing)) return _surface;
        using (writing)
        {
            using (var drawing = _context!.BeginDraw(_target!, writing!))
            {
                drawing.Clear(new(22 / 255f, 119 / 255f, 1, 1));
                drawing.FillRectangle(new Rect(0, info.PixelHeight / 2d, info.PixelWidth, info.PixelHeight / 2d), new(82 / 255f, 196 / 255f, 26 / 255f, 1));
                drawing.FillRectangle(new Rect(0, 0, info.PixelWidth, 2), System.Numerics.Vector4.One);
                drawing.FillRectangle(new Rect(0, Math.Max(0, info.PixelHeight - 2), info.PixelWidth, Math.Min(2, info.PixelHeight)), System.Numerics.Vector4.One);
            }
            writing!.Publish(); _dirty = false; SubmittedFrames++;
        }
        return _surface;
    }
    private void Check()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(Direct2DGpuDiagnosticProducer));
        (_device ?? throw new InvalidOperationException("Attach before using the producer.")).Check();
    }
    private void ReleaseTarget()
    { try { _target?.Dispose(); } finally { _target = null; _surface?.Dispose(); _surface = null; } }
    public void Detach()
    { try { ReleaseTarget(); } finally { _context?.Dispose(); _context = null; _device = null; _info = null; } }
    public void Dispose() { if (_disposed) return; Detach(); _disposed = true; }
}
