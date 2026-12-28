using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.Rendering.ThreeD.Direct3D11;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Composition;
using Control = System.Windows.Forms.Control;

namespace MicroSugar.Mxui.WinForms.Rendering.ThreeD;

/// <summary>Optional D3D11 native viewport and same-device GPU texture presenter. An injected
/// graphics device is borrowed; otherwise this explicit host owns its device. Default 2D is unchanged.</summary>
public sealed class WinFormsDirect3D11SurfaceHost : NativeRender3DSurfaceHost,
    IRenderSurfaceGpuFeature, IGpuSurfacePresentationFeature, IRenderSurfaceGraphicsDeviceFeature, IGpuMeshDiagnosticsFeature
{
    private readonly SurfaceControl _view;
    private readonly NativeViewportVisibility _visibility;
    private Direct3D11Device _device;
    private readonly bool _ownsDevice;
    private Direct3D11SwapChain? _presenter;
    private Direct3D11Cube? _cube;
    private IGpuSurfaceLease? _nativeSurface, _externalOutput;
    private Direct3D11Cube.Target? _target;
    private bool _presentedDuringFrame;
    private readonly GpuMeshUploadDiagnostics _emptyMeshDiagnostics = new();
    public GpuMeshUploadDiagnostics MeshDiagnostics => _cube?.MeshDiagnostics ?? _emptyMeshDiagnostics;
    public IGraphicsDevice GraphicsDevice { get { Check(); EnsureDevice(); return _device; } }
    public GpuBackend GpuBackend => GpuBackend.Direct3D;
    public Guid DeviceId => _device.DeviceId;
    public long PresentedFrames => _presenter?.PresentedFrames ?? 0;
    public override string Backend => "WinForms D3D11 / shared-device native viewport";
    public WinFormsDirect3D11SurfaceHost(Direct3D11Device? device = null)
    { _ownsDevice = device is null; _device = device ?? new Direct3D11Device(); _device.Check(); _view = new(this); _visibility = new(_view, () => Refresh()); _visibility.Start(); PlatformView = new PlatformView<Control>(_view, 0, Dispose); }
    private sealed class SurfaceControl : Control
    {
        private readonly WinFormsDirect3D11SurfaceHost _owner;
        private bool _pressed;
        public SurfaceControl(WinFormsDirect3D11SurfaceHost owner)
        { _owner = owner; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true); }
        protected override void Dispose(bool disposing)
        {
            // Parent Form disposal must release the owning host/device too. The host marks
            // itself disposing before it calls back into this control, so recursion is bounded.
            if (disposing && !_owner.IsDisposed) { _owner.Dispose(); return; }
            base.Dispose(disposing);
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); _owner.Refresh(true); }
        protected override void OnHandleDestroyed(EventArgs e) { _owner.ReleaseTargets(); base.OnHandleDestroyed(e); _owner.Refresh(); }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); _owner.Refresh(); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); _owner.Refresh(); }
        protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); _owner.Refresh(); }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) => _owner.Draw();
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button != MouseButtons.Left || !_owner.InputEnabled) return; _pressed = true; Capture = true; _owner.Mouse(e, PointerPhase.Pressed); }
        protected override void OnMouseMove(MouseEventArgs e) => _owner.Mouse(e, PointerPhase.Moved);
        protected override void OnMouseUp(MouseEventArgs e) { if (!_pressed) return; _pressed = false; _owner.Mouse(e, PointerPhase.Released); Capture = false; }
        protected override void OnMouseCaptureChanged(EventArgs e)
        { base.OnMouseCaptureChanged(e); if (_pressed && !Capture) { _pressed = false; _owner.Pointer(new(PointerPhase.Cancelled, PointerDeviceType.Mouse)); } }
    }
    private void Mouse(MouseEventArgs e, PointerPhase phase)
    { var scale = _view.DeviceDpi / 96d; Pointer(new(phase, PointerDeviceType.Mouse) { X = e.X / scale, Y = e.Y / scale, Button = e.Button == MouseButtons.Left ? MouseButton.Left : MouseButton.None }); }
    private void Refresh(bool device = false)
    {
        if (IsDisposed || _view is null) return; var scale = _view.DeviceDpi / 96d;
        UpdateSurface(new(_view.ClientSize.Width / scale, _view.ClientSize.Height / scale), _view.ClientSize.Width, _view.ClientSize.Height, scale, _view.IsHandleCreated, _visibility.IsVisible, device);
    }
    private void EnsureDevice()
    {
        if (_device.IsDisposed)
        {
            if (!_ownsDevice) throw new ObjectDisposedException("Borrowed graphics device");
            _device = new Direct3D11Device();
        }
    }
    private void EnsurePresenter(int width, int height)
    {
        EnsureDevice(); _presenter ??= new(_device, _view.Handle, width, height);
        _presenter.Resize(width, height);
    }
    private void Draw()
    {
        if (IsDisposed) return; Refresh(); if (!IsAvailable || !IsVisible || Info.PixelWidth <= 0 || Info.PixelHeight <= 0) return;
        try
        {
            EnsureDevice(); _presentedDuringFrame = false; SurfaceFrame();
            if (_presentedDuringFrame) return;
            if (_externalOutput is { IsValid: true })
            { TryPresent(_externalOutput, new Rect(Info.LogicalSize)); return; }
            if (_nativeSurface is not { IsValid: true } || _nativeSurface.Descriptor.PixelWidth != Info.PixelWidth || _nativeSurface.Descriptor.PixelHeight != Info.PixelHeight)
            {
                ReleaseNativeTarget(); _cube ??= new(_device);
                _nativeSurface = _device.CreateGpuSurface(Info.PixelWidth, Info.PixelHeight);
                if (!_nativeSurface.TryBeginWrite(out var setup)) throw new InvalidOperationException("New native texture is busy.");
                using (setup) _target = _cube.CreateTarget(setup!);
            }
            if (!_nativeSurface.TryBeginWrite(out var writing)) return;
            using (writing)
            {
                // Draw the submitted content like the GL, WinUI and session paths do; the
                // legacy vertex-colour cube ignored scenes, materials and lighting.
                var frame = LatestFrame;
                var transparent = frame?.Transparent == true;
                if (frame?.SceneSubmission is { } scene)
                    _cube!.DrawScene(_target!, Info.PixelWidth, Info.PixelHeight, transparent, scene);
                else
                {
                    var batches = frame?.Batches ?? Array.Empty<GpuTriangleBatch>();
                    if (frame is { HasContent: true } && batches.Count == 0) batches = Render3DContent.Cube(System.Numerics.Matrix4x4.Identity);
                    _cube!.Draw(_target!, frame?.ViewProjection ?? System.Numerics.Matrix4x4.Identity, Info.PixelWidth, Info.PixelHeight, transparent, batches);
                }
                writing!.Publish();
            }
            EnsurePresenter(Info.PixelWidth, Info.PixelHeight); _presenter!.TryPresent(_nativeSurface);
        }
        catch (Exception error)
        {
            ReleaseTargets();
            if (_ownsDevice && unchecked((uint)error.HResult) is 0x887A0005 or 0x887A0006 or 0x887A0007 or 0x887A0020) _device.Dispose();
            ReportError(error);
        }
    }
    public IGpuSurfaceLease CreateGpuSurface(int pixelWidth, int pixelHeight) { Check(); EnsureDevice(); return _device.CreateGpuSurface(pixelWidth, pixelHeight); }
    public bool CanImport(GpuSurfaceDescriptor descriptor) => !IsDisposed && _device.CanImport(descriptor);
    public bool TryPresent(IGpuSurfaceLease surface, Rect destination)
    {
        Check(); if (!CanImport(surface.Descriptor)) throw new NotSupportedException("The texture must use this device/queue/generation.");
        if (destination != new Rect(Info.LogicalSize)) throw new NotSupportedException("Native presentation covers the whole viewport.");
        _externalOutput = surface;
        if (!IsAvailable || !IsVisible || Info.PixelWidth <= 0 || Info.PixelHeight <= 0) return false;
        // Fit() may cap producer resolution. DXGI stretches that back buffer to the native
        // HWND; do not allocate an uncapped full-size intermediate or CPU upscale it.
        EnsurePresenter(surface.Descriptor.PixelWidth, surface.Descriptor.PixelHeight);
        _presentedDuringFrame = true; return _presenter!.TryPresent(surface);
    }
    private void ReleaseNativeTarget()
    { _target?.Dispose(); _target = null; _nativeSurface?.Dispose(); _nativeSurface = null; }
    private void ReleaseTargets()
    { _externalOutput = null; ReleaseNativeTarget(); _cube?.Dispose(); _cube = null; _presenter?.Dispose(); _presenter = null; }
    public override void SetFrame(Rect rect)
    { Check(); var s = _view.DeviceDpi / 96d; _view.SetBounds((int)Math.Round(rect.X * s), (int)Math.Round(rect.Y * s), Math.Max(0, (int)Math.Ceiling(rect.Width * s)), Math.Max(0, (int)Math.Ceiling(rect.Height * s))); Refresh(); }
    public override void RequestFrame() { Check(); if (IsAvailable && IsVisible) _view.Invalidate(); }
    public override bool RequestFocus() => !IsDisposed && _view.Focus();
    public override void ReleasePointer() { if (!_view.IsDisposed) _view.Capture = false; }
    protected override void DisposeNative() { try { _visibility.Dispose(); ReleaseTargets(); _view.Dispose(); } finally { if (_ownsDevice) _device.Dispose(); } }
}
