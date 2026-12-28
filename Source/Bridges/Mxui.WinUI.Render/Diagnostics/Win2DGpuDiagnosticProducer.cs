using Microsoft.Graphics.Canvas;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.WinUI.Rendering;

/// <summary>Small engine-free GPU producer demonstrating the Viewport3D/composition import contract.
/// It is not a 3D renderer and owns no presentation host.</summary>
public sealed class Win2DGpuDiagnosticProducer : IGpuSurfaceProducer
{
    private IRenderSurfaceGpuFeature? _device;
    private IGpuSurfaceLease? _surface;
    private RenderSurfaceInfo? _info;
    private bool _disposed;
    public void Attach(IRenderSurfaceGpuFeature device)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(Win2DGpuDiagnosticProducer));
        if (_device is not null) throw new InvalidOperationException("Producer already attached.");
        if (device.GpuBackend != GpuBackend.Direct3D) throw new NotSupportedException("This diagnostic producer uses Win2D.");
        _device = device;
    }
    public void Resize(RenderSurfaceInfo info)
    {
        if (_disposed || _device is null) throw new InvalidOperationException("Attach before Resize.");
        _surface?.Dispose(); _surface = null; _info = info;
        if (info.PixelWidth > 0 && info.PixelHeight > 0) _surface = _device.CreateGpuSurface(info.PixelWidth, info.PixelHeight);
    }
    public IGpuSurfaceLease? Render(RenderFrame frame)
    {
        if (_disposed || _device is null || _info is null) throw new InvalidOperationException("Attach and Resize before Render.");
        if (_surface is not null && !_surface.IsValid)
        { _surface.Dispose(); _surface = _device.CreateGpuSurface(_info.PixelWidth, _info.PixelHeight); }
        if (_surface is null || !_surface.TryBeginWrite(out var writing)) return _surface;
        using (writing)
        {
            var target = writing!.GetResource<CanvasRenderTarget>();
            using (var drawing = target.CreateDrawingSession())
            {
                drawing.Clear(Windows.UI.Color.FromArgb(255, 22, 119, 255));
                var w = _surface.Descriptor.PixelWidth; var h = _surface.Descriptor.PixelHeight;
                drawing.FillRectangle(0, h / 2f, w, h / 2f, Windows.UI.Color.FromArgb(255, 82, 196, 26));
                drawing.DrawRectangle(2, 2, Math.Max(0, w - 4), Math.Max(0, h - 4), Windows.UI.Color.FromArgb(255, 255, 255, 255), 2);
            }
            writing.Publish();
        }
        return _surface;
    }
    public void Detach() { _surface?.Dispose(); _surface = null; _device = null; _info = null; }
    public void Dispose() { if (_disposed) return; Detach(); _disposed = true; }
}
