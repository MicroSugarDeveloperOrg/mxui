using CoreGraphics;
using Foundation;
using Metal;
using MetalKit;
using UIKit;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.Rendering.ThreeD.Metal;

namespace MicroSugar.Mxui.iOS.Rendering.ThreeD;

[System.Runtime.Versioning.SupportedOSPlatform("ios15.0")]
public sealed class IOSMetalSurfaceHost : NativeRender3DSurfaceHost, IGpuMeshDiagnosticsFeature
{
    private readonly SurfaceView _view;
    private readonly Delegate _delegate;
    private MetalCubePresenter? _pipeline;
    private readonly GpuMeshUploadDiagnostics _emptyMeshDiagnostics = new();
    public GpuMeshUploadDiagnostics MeshDiagnostics => _pipeline?.MeshDiagnostics ?? _emptyMeshDiagnostics;
    private readonly List<NSObject> _notifications = new();
    private bool _foreground = true;
    public override string Backend => "iOS MetalKit / native depth viewport (not texture import)";
    public IOSMetalSurfaceHost()
    {
        var device = MTLDevice.SystemDefault ?? throw new NotSupportedException("Metal is unavailable.");
        _view = new(CGRect.Empty, device, this);
        try
        {
            _delegate = new(this); _view.Delegate = _delegate; _view.Paused = true; _view.EnableSetNeedsDisplay = true;
            _view.AutoResizeDrawable = false; _view.ColorPixelFormat = MTLPixelFormat.BGRA8Unorm; _view.DepthStencilPixelFormat = MTLPixelFormat.Depth32Float;
            PlatformView = new PlatformView<UIView>(_view, _view.Handle, Dispose);
            _notifications.Add(NSNotificationCenter.DefaultCenter.AddObserver(UIApplication.DidEnterBackgroundNotification, _ => { _foreground = false; Refresh(); }));
            _notifications.Add(NSNotificationCenter.DefaultCenter.AddObserver(UIApplication.DidBecomeActiveNotification, _ => { _foreground = true; Refresh(); if (!IsDisposed) RequestFrame(); }));
        }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, Unsubscribe, () => _view.Delegate = null, () => _delegate?.Dispose(), _view.Dispose); throw; }
    }
    private sealed class SurfaceView(CGRect rect, IMTLDevice device, IOSMetalSurfaceHost owner) : MTKView(rect, device)
    {
        public override void MovedToWindow() { base.MovedToWindow(); owner.Refresh(); }
        public override void LayoutSubviews() { base.LayoutSubviews(); owner.Refresh(); }
        public override void TouchesBegan(NSSet touches, UIEvent? evt) { owner.Touch(touches, PointerPhase.Pressed); }
        public override void TouchesMoved(NSSet touches, UIEvent? evt) { owner.Touch(touches, PointerPhase.Moved); }
        public override void TouchesEnded(NSSet touches, UIEvent? evt) { owner.Touch(touches, PointerPhase.Released); }
        public override void TouchesCancelled(NSSet touches, UIEvent? evt) { owner.Touch(touches, PointerPhase.Cancelled); }
    }
    private sealed class Delegate(IOSMetalSurfaceHost owner) : MTKViewDelegate
    {
        public override void DrawableSizeWillChange(MTKView view, CGSize size) { }
        public override void Draw(MTKView view) => owner.Draw();
    }
    private void Touch(NSSet touches, PointerPhase phase)
    {
        if (touches.AnyObject is not UITouch touch) return; var p = touch.LocationInView(_view);
        Pointer(new(phase, PointerDeviceType.Touch) { X = p.X, Y = p.Y, Button = MouseButton.Left });
    }
    private void Refresh()
    {
        if (IsDisposed || _view is null) return; var scale = (double)(_view.Window?.Screen.Scale ?? _view.ContentScaleFactor);
        if (scale <= 0) scale = 1;
        UpdateSurface(new(_view.Bounds.Width, _view.Bounds.Height), (int)Math.Ceiling(_view.Bounds.Width * scale), (int)Math.Ceiling(_view.Bounds.Height * scale), scale, _view.Window is not null, _foreground && !_view.Hidden);
    }
    private void Draw()
    {
        if (IsDisposed || !IsAvailable || !IsVisible) return;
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
    public override void RequestFrame() { Check(); if (IsAvailable && IsVisible) _view.SetNeedsDisplay(); }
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