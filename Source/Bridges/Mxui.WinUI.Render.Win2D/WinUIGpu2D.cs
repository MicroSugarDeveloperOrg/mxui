using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Win2D;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.WinUI.Rendering;

/// <summary>Explicit whole-scene GPU 2D with the same graphics foundation as WinForms.
/// An injected device is borrowed. No Render3D initialization or CPU snapshot fallback.</summary>
public static class WinUIGpu2D
{
    public static WinUIRenderSurfaceHost CreateHost(Direct3D11Device? device = null,
        long maximumFrameBytes = 128L * 1024 * 1024)
    {
        WinUIRenderSurfaceHost? host = null;
        var backend = Win2DGpuDrawingBackend.CreateForCanvasPresentation(
            (target, info) => host!.PresentCanvas(target, info), device, maximumFrameBytes);
        try { return host = new WinUIRenderSurfaceHost(true, backend, drawingDevice: backend.NativeDrawingDevice, drawingDeviceProvider: () => backend.NativeDrawingDevice); }
        catch { backend.Dispose(); throw; }
    }
    /// <summary>Explicit native scRGB output. SDR retains the established Win2D path.</summary>
    public static WinUIRenderSurfaceHost CreateHost(GpuColorSpace colorSpace, long maximumFrameBytes = 256L * 1024 * 1024)
    {
        if (colorSpace == GpuColorSpace.Srgb) return CreateHost(maximumFrameBytes: maximumFrameBytes);
        if (colorSpace != GpuColorSpace.ExtendedLinearSrgb) throw new NotSupportedException("WinUI HDR composition requires native FP16 scRGB.");
        WinUIRenderSurfaceHost? host = null;
        var backend = new WinUIHdrDrawingFeature(() => host!.Info, () => host!.RequestFrame(), maximumFrameBytes);
        try { return host = new(true, backend); }
        catch { backend.Dispose(); throw; }
    }
}
