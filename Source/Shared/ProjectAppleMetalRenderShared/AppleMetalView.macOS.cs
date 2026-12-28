using AppKit;
using CoreGraphics;
using Metal;
using MetalKit;

#if MXUI_SKIA_METAL
namespace MicroSugar.Mxui.macOS.Rendering.Skia;
#else
namespace MicroSugar.Mxui.macOS.Rendering.Metal;
#endif

#if MXUI_SKIA_METAL
public sealed partial class AppleSkiaMetalRenderSurfaceHost
#else
public sealed partial class AppleMetalRenderSurfaceHost
#endif
{
    private NSView? _input;
    private sealed class View(IMTLDevice device) : MTKView(CGRect.Empty, device)
    {
        public override bool IsFlipped => true;
        public override bool IsOpaque => false;
        public override NSView? HitTest(CGPoint point) => null;
    }
    private void InitializeNative()
    {
        _host = new MacOSRenderSurfaceHost(enableDrawing: false);
        _input = ((PlatformView<NSView>)_host.PlatformView).View!;
        var device = MTLDevice.SystemDefault ?? throw new NotSupportedException("A native Metal device is required.");
        _view = new View(device) { Paused = true, EnableSetNeedsDisplay = true, AutoResizeDrawable = false,
            FramebufferOnly = true, ColorPixelFormat = MTLPixelFormat.BGRA8Unorm, DepthStencilPixelFormat = MTLPixelFormat.Invalid,
            ClearColor = new MTLClearColor(0, 0, 0, 0) };
        _delegate = new(this); _view.Delegate = _delegate; _input.AddSubview(_view);
        // The input/IME view remains the hit target. Neither it nor the Metal
        // drawable may claim opacity; otherwise AppKit discards desktop alpha.
        if (_input.Layer is { } parentLayer) parentLayer.Opaque = false;
        if (_view.Layer is { } layer) layer.Opaque = false;
        PlatformView = new PlatformView<NSView>(_input, _input.Handle.Handle, Dispose);
    }
    private void LayoutNative() { if (_input is not null && _view is not null) _view.Frame = _input.Bounds; }
    private void QueueNative() => _view!.NeedsDisplay = true;
    private void FlushNativeSemantics() => ((MacOSRenderSurfaceHost)_host).FlushSemanticUpdates();
}
