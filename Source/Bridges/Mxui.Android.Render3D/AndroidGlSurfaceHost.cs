using Android.Content;
using Android.Opengl;
using Android.Views;
using Javax.Microedition.Khronos.Egl;
using Javax.Microedition.Khronos.Opengles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.Rendering.ThreeD.OpenGL;
using AView = Android.Views.View;

namespace MicroSugar.Mxui.Android.Rendering.ThreeD;

/// <summary>Optional interactive GLES3 viewport, separate from software Canvas. GLSurfaceView
/// owns EGL/depth/context thread; dirty mode and one latest submission avoid a continuous loop.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("android24.0")]
public sealed class AndroidGlSurfaceHost : NativeRender3DSurfaceHost, IGpuMeshDiagnosticsFeature
{
    private readonly GlView _view;
    private readonly Driver _driver;
    private bool _queued, _paused;
    private int _width, _height;
    public override string Backend => "Android GLSurfaceView / GLES3 native depth viewport (not texture import)";
    public AndroidGlSurfaceHost(Context context)
    {
        _view = new GlView(context, this); _driver = new Driver(this);
        // Focus belongs to the rendered content, not the entire native surface.
        if (OperatingSystem.IsAndroidVersionAtLeast(26)) _view.DefaultFocusHighlightEnabled = false;
        try
        {
            _view.SetEGLContextClientVersion(3);
            _view.SetEGLConfigChooser(8, 8, 8, 8, 16, 0);
            _view.PreserveEGLContextOnPause = false;
            _view.SetRenderer(_driver); _view.RenderMode = Rendermode.WhenDirty;
            PlatformView = new PlatformView<AView>(_view, 0, Dispose);
        }
        catch { _view.Dispose(); _driver.Dispose(); throw; }
    }
    private readonly GpuMeshUploadDiagnostics _emptyMeshDiagnostics = new();
    public GpuMeshUploadDiagnostics MeshDiagnostics => _driver?.MeshDiagnostics ?? _emptyMeshDiagnostics;
    private sealed class GlView(Context context, AndroidGlSurfaceHost owner) : GLSurfaceView(context)
    {
        private int _activePointer = -1;
        public override void Draw(global::Android.Graphics.Canvas canvas)
        {
            base.Draw(canvas);
            // SurfaceView participates in a separate compositor layer. An ancestor redraw
            // (for example scrolling the sibling commands) may invalidate that layer's
            // presentation without changing authored 3D content. Re-present the mailbox
            // on exposure; dirty mode still schedules no frames while the UI is idle.
            if (owner.IsAvailable && owner.IsVisible && owner.LatestFrame is not null)
                RequestRender();
        }

        internal void ReleaseGesture() { _activePointer = -1; Parent?.RequestDisallowInterceptTouchEvent(false); }
        protected override void OnAttachedToWindow() { base.OnAttachedToWindow(); owner.Resume(); }
        protected override void OnDetachedFromWindow() { owner.Pause(); base.OnDetachedFromWindow(); }
        protected override void OnWindowVisibilityChanged(ViewStates visibility)
        { base.OnWindowVisibilityChanged(visibility); if (visibility == ViewStates.Visible) owner.Resume(); else owner.Pause(); }
        protected override void OnSizeChanged(int w, int h, int oldw, int oldh) { base.OnSizeChanged(w, h, oldw, oldh); owner.Refresh(); }
        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (e is null || !owner.InputEnabled) return base.OnTouchEvent(e);
            if (e.ActionMasked == MotionEventActions.Down) _activePointer = e.GetPointerId(e.ActionIndex);
            if (e.ActionMasked == MotionEventActions.PointerUp && e.GetPointerId(e.ActionIndex) != _activePointer) return true;
            var phase = e.ActionMasked switch { MotionEventActions.Down => PointerPhase.Pressed, MotionEventActions.Move => PointerPhase.Moved, MotionEventActions.Up or MotionEventActions.PointerUp => PointerPhase.Released, MotionEventActions.Cancel => PointerPhase.Cancelled, _ => (PointerPhase?)null };
            if (phase is null) return true;
            if (_activePointer < 0) return true;
            var id = _activePointer; var index = e.FindPointerIndex(id);
            if (index < 0) { owner.Pointer(new(PointerPhase.Cancelled, PointerDeviceType.Touch) { PointerId = id }); ReleaseGesture(); return true; }
            if (phase == PointerPhase.Pressed) Parent?.RequestDisallowInterceptTouchEvent(true);
            var density = Math.Max(.01, Resources?.DisplayMetrics?.Density ?? 1);
            owner.Pointer(new(phase.Value, PointerDeviceType.Touch) { X = e.GetX(index) / density, Y = e.GetY(index) / density, PointerId = id, Button = MouseButton.Left });
            if (phase is PointerPhase.Released or PointerPhase.Cancelled) ReleaseGesture();
            return true;
        }
    }
    private sealed class Driver(AndroidGlSurfaceHost owner) : Java.Lang.Object, GLSurfaceView.IRenderer
    {
        private OpenGlCube? _cube;
        internal GpuMeshUploadDiagnostics? MeshDiagnostics => _cube?.MeshDiagnostics;
        private int _width, _height;
        public void OnSurfaceCreated(IGL10? gl, Javax.Microedition.Khronos.Egl.EGLConfig? config)
        {
            try { _cube?.Abandon(); _cube = null; if (owner.IsDisposed) return; _cube = new(true); owner.Post(() => owner.Refresh(newDevice: true)); }
            catch (Exception error) { owner.Post(() => owner.ReportError(error)); }
        }
        public void OnSurfaceChanged(IGL10? gl, int width, int height)
        { _width = width; _height = height; owner.Post(() => { owner._width = width; owner._height = height; owner.Refresh(); }); }
        public void OnDrawFrame(IGL10? gl)
        {
            if (owner.IsDisposed) { ReleaseOnGlThread(); return; }
            try { (_cube ??= new(true)).Draw(owner.LatestFrame, _width, _height); }
            catch (Exception error) { try { ReleaseOnGlThread(); } catch { } owner.Post(() => owner.ReportError(error)); }
        }
        internal void ReleaseOnGlThread()
        {
            if (EGL14.EglGetCurrentContext()?.Equals(EGL14.EglNoContext) == false) _cube?.Dispose(); else _cube?.Abandon();
            _cube = null;
        }
    }
    private void Post(Action action) => _view.Post(() => { if (!IsDisposed) action(); });
    private void Refresh(bool newDevice = false)
    {
        if (IsDisposed || _view is null) return;
        var scale = Math.Max(.01, _view.Resources?.DisplayMetrics?.Density ?? 1);
        UpdateSurface(new(_view.Width / scale, _view.Height / scale), _width, _height, scale,
            _view.IsAttachedToWindow && !_paused && _width > 0 && _height > 0, _view.IsShown, newDevice);
    }
    /// <summary>Call from the Activity foreground callback. Window visibility also handles normal hide.</summary>
    public void Resume() { if (IsDisposed || _view is null) return; if (_paused) { _paused = false; _view.OnResume(); } Refresh(); }
    /// <summary>Forward Activity configuration changes, including density changes without a resize.</summary>
    public void RefreshDisplay() { Check(); Refresh(); }
    /// <summary>GLSurfaceView may wait for its GL thread here (platform lifecycle contract).</summary>
    public void Pause() { if (IsDisposed || _view is null || _paused) return; _paused = true; Refresh(); _view.OnPause(); _width = _height = 0; }
    public override void SetFrame(Rect rect) { Check(); MxuiPlatformCommands.ApplyFrame(_view, rect); Refresh(); }
    public override void RequestFrame()
    {
        Check(); if (_queued || !IsAvailable || !IsVisible) return; _queued = true;
        Post(() => { if (!_queued) return; _queued = false; SurfaceFrame(); });
    }
    public override void CancelFrame() => _queued = false;
    protected override void Submitted() => _view.RequestRender();
    public override bool RequestFocus() => !IsDisposed && _view.RequestFocus();
    public override void ReleasePointer() => _view.ReleaseGesture();
    protected override void DisposeNative()
    {
        _queued = false;
        // Queue cleanup on the context thread. No explicit UI Join or CPU/GPU fence wait.
        _view.QueueEvent(_driver.ReleaseOnGlThread);
        _view.Visibility = ViewStates.Gone;
        if (_view.Parent is ViewGroup parent) parent.RemoveView(_view);
        _view.Dispose();
        // The renderer peer is kept by GLSurfaceView until its render thread exits.
    }
}