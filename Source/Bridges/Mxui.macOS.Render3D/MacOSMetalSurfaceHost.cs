using AppKit;
using CoreGraphics;
using Foundation;
using Metal;
using MetalKit;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.Rendering.ThreeD.Metal;

namespace MicroSugar.Mxui.macOS.Rendering.ThreeD;

[System.Runtime.Versioning.SupportedOSPlatform("macos14.0")]
public sealed class MacOSMetalSurfaceHost : NativeRender3DSurfaceHost, IGpuMeshDiagnosticsFeature
{
    private readonly SurfaceView _view;
    private readonly Delegate _delegate;
    private MetalCubePresenter? _pipeline;
    private readonly GpuMeshUploadDiagnostics _emptyMeshDiagnostics = new();
    public GpuMeshUploadDiagnostics MeshDiagnostics => _pipeline?.MeshDiagnostics ?? _emptyMeshDiagnostics;
    private readonly List<NSObject> _notifications = new();
    public override string Backend => "macOS MetalKit / native depth viewport (not texture import)";
    public MacOSMetalSurfaceHost()
    {
        var device = MTLDevice.SystemDefault ?? throw new NotSupportedException("Metal is unavailable.");
        _view = new(CGRect.Empty, device, this);
        try
        {
            _delegate = new(this); _view.Delegate = _delegate;
            _view.Paused = true; _view.EnableSetNeedsDisplay = true; _view.AutoResizeDrawable = false;
            _view.ColorPixelFormat = MTLPixelFormat.BGRA8Unorm; _view.DepthStencilPixelFormat = MTLPixelFormat.Depth32Float;
            PlatformView = new PlatformView<NSView>(_view, _view.Handle, Dispose);
            foreach (var notification in new[] { NSWindow.DidChangeBackingPropertiesNotification, NSWindow.DidMiniaturizeNotification, NSWindow.DidDeminiaturizeNotification, NSWindow.DidBecomeKeyNotification })
                _notifications.Add(NSNotificationCenter.DefaultCenter.AddObserver(notification, message =>
                { if (!IsDisposed && message.Object?.Equals(_view.Window) == true) { Refresh(); RequestFrame(); } }));
        }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, Unsubscribe, () => _view.Delegate = null, () => _delegate?.Dispose(), _view.Dispose); throw; }
    }
    private sealed class SurfaceView(CGRect rect, IMTLDevice device, MacOSMetalSurfaceHost owner) : MTKView(rect, device)
    {
        public override bool IsFlipped => true;
        public override void ViewDidMoveToWindow() { base.ViewDidMoveToWindow(); owner.Refresh(); }
        public override void MouseDown(NSEvent e) => owner.Mouse(e, PointerPhase.Pressed);
        public override void MouseDragged(NSEvent e) => owner.Mouse(e, PointerPhase.Moved);
        public override void MouseUp(NSEvent e) => owner.Mouse(e, PointerPhase.Released);
    }
    private sealed class Delegate(MacOSMetalSurfaceHost owner) : MTKViewDelegate
    { public override void DrawableSizeWillChange(MTKView view, CGSize size) { } public override void Draw(MTKView view) => owner.Draw(); }
    private void Mouse(NSEvent e, PointerPhase phase)
    { var p = _view.ConvertPointFromView(e.LocationInWindow, null); Pointer(new(phase, PointerDeviceType.Mouse) { X = p.X, Y = p.Y, Button = MouseButton.Left }); }
    private void Refresh()
    {
        if (IsDisposed || _view is null) return; var scale = (double)(_view.Window?.BackingScaleFactor ?? 1);
        UpdateSurface(new(_view.Bounds.Width, _view.Bounds.Height), (int)Math.Ceiling(_view.Bounds.Width * scale), (int)Math.Ceiling(_view.Bounds.Height * scale), scale, _view.Window is not null, !_view.Hidden && _view.Window?.IsMiniaturized != true);
    }
    private void Draw()
    {
        if (IsDisposed) return; Refresh(); if (!IsAvailable || !IsVisible) return;
        try
        {
            SurfaceFrame(); var frame = LatestFrame;
            if (frame is not null)
            { var size = new CGSize(frame.Info.PixelWidth, frame.Info.PixelHeight); if (!_view.DrawableSize.Equals(size)) _view.DrawableSize = size; }
            (_pipeline ??= new(_view, () => _view.BeginInvokeOnMainThread(() => { if (!IsDisposed) RequestFrame(); }), error => _view.BeginInvokeOnMainThread(() => { if (!IsDisposed) ReportError(error); }))).Draw(_view, frame);
        }
        catch (Exception error) { try { _pipeline?.Dispose(); } catch { } _pipeline = null; ReportError(error); }
    }
    public override void SetFrame(Rect rect) { Check(); _view.Frame = new(rect.X, rect.Y, rect.Width, rect.Height); Refresh(); }
    public override void RequestFrame() { Check(); if (IsAvailable && IsVisible) _view.NeedsDisplay = true; }
    protected override void DisposeNative()
    {
        DrawingSessionCleanup.Run(Unsubscribe, () => _view.Delegate = null, () => _pipeline?.Dispose(),
            _view.RemoveFromSuperview, _delegate.Dispose, _view.Dispose);
        _pipeline = null;
    }
    private void Unsubscribe()
    {
        var tokens = _notifications.ToArray(); _notifications.Clear();
        DrawingSessionCleanup.Run(tokens.Select<NSObject, Action>(token => () =>
        { try { NSNotificationCenter.DefaultCenter.RemoveObserver(token); } finally { token.Dispose(); } }).ToArray());
    }
}