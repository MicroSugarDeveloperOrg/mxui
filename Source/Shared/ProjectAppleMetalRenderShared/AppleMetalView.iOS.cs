using CoreGraphics;
using Metal;
using MetalKit;
using UIKit;

#if MXUI_SKIA_METAL
namespace MicroSugar.Mxui.iOS.Rendering.Skia;
#else
namespace MicroSugar.Mxui.iOS.Rendering.Metal;
#endif

#if MXUI_SKIA_METAL
public sealed partial class AppleSkiaMetalRenderSurfaceHost
#else
public sealed partial class AppleMetalRenderSurfaceHost
#endif
{
    private UIView? _input;
    private void InitializeNative()
    {
        _host = new IOSRenderSurfaceHost(enableDrawing: false);
        _input = ((PlatformView<UIView>)_host.PlatformView).View!;
        var device = MTLDevice.SystemDefault ?? throw new NotSupportedException("A native Metal device is required.");
        _view = new MTKView(CGRect.Empty, device) { Paused = true, EnableSetNeedsDisplay = true, AutoResizeDrawable = false,
            FramebufferOnly = true, ColorPixelFormat = MTLPixelFormat.BGRA8Unorm, DepthStencilPixelFormat = MTLPixelFormat.Invalid,
            UserInteractionEnabled = false, Opaque = false, ClearColor = new MTLClearColor(0, 0, 0, 0) };
        _delegate = new(this); _view.Delegate = _delegate; _input.AddSubview(_view);
        PlatformView = new PlatformView<UIView>(_input, _input.Handle.Handle, Dispose);
    }
    private void LayoutNative()
    {
        if (_input is null || _view is null) return;
        var bounds = _input.Bounds;
        if (_view.Frame != bounds) _view.Frame = bounds;
        // UIKit's input view can still report 1x while its surface already
        // targets a Retina display. Use the same scale as the frame contract.
        var scale = (nfloat)_host.Surface.Info.ScaleX;
        if (_view.ContentScaleFactor != scale) _view.ContentScaleFactor = scale;
    }
    private void QueueNative() => _view!.SetNeedsDisplay();
    private void FlushNativeSemantics() => ((IOSRenderSurfaceHost)_host).FlushSemanticUpdates();
}
