using MicroSugar.Mxui.Rendering;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.Rendering.ThreeD.OpenGL;
using Control = System.Windows.Forms.Control;

namespace MicroSugar.Mxui.WinForms.Rendering.ThreeD;

/// <summary>Optional hardware WGL native viewport; one own-DC child, double-buffered depth,
/// on-demand native paint. No engine/ANGLE dependency or bitmap readback.</summary>
public sealed class WinFormsGlSurfaceHost : NativeRender3DSurfaceHost, IGpuMeshDiagnosticsFeature
{
    private readonly SurfaceControl _view;
    private readonly NativeViewportVisibility _visibility;
    private nint _dc, _context;
    private OpenGlCube? _cube;
    private readonly GpuMeshUploadDiagnostics _emptyMeshDiagnostics = new();
    public GpuMeshUploadDiagnostics MeshDiagnostics => _cube?.MeshDiagnostics ?? _emptyMeshDiagnostics;
    public override string Backend => "WinForms WGL / native depth viewport (not texture import)";
    public WinFormsGlSurfaceHost()
    { _view = new(this); _visibility = new(_view, () => Refresh()); _visibility.Start(); PlatformView = new PlatformView<Control>(_view, 0, Dispose); }
    private sealed class SurfaceControl : Control
    {
        private readonly WinFormsGlSurfaceHost _owner;
        private bool _pressed;
        public SurfaceControl(WinFormsGlSurfaceHost owner)
        { _owner = owner; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true); }
        protected override void Dispose(bool disposing)
        {
            // A native parent owns the child and must retire its host, mailbox and
            // subscriptions too. Host.Dispose marks itself disposing before returning
            // here, so the second call completes base disposal without recursion.
            if (disposing && !_owner.IsDisposed) { _owner.Dispose(); return; }
            base.Dispose(disposing);
        }
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ClassStyle |= 0x20; return p; } }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); _owner.Refresh(true); }
        protected override void OnHandleDestroyed(EventArgs e) { _owner.ReleaseGl(); base.OnHandleDestroyed(e); _owner.Refresh(); }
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
    private void InitializeGl()
    {
        if (_context != 0) return; _dc = GetDC(_view.Handle); if (_dc == 0) throw new InvalidOperationException("No WGL DC.");
        var p = new PixelFormat { Size = 40, Version = 1, Flags = 0x25, ColorBits = 32, AlphaBits = 8, DepthBits = 24 };
        var format = GetPixelFormat(_dc);
        if (format == 0) { format = ChoosePixelFormat(_dc, ref p); if (format == 0 || !SetPixelFormat(_dc, format, ref p)) throw new NotSupportedException("No WGL depth pixel format."); }
        _context = wglCreateContext(_dc);
        if (_context == 0 || !wglMakeCurrent(_dc, _context)) throw new NotSupportedException("WGL context unavailable.");
        _cube = new();
    }
    private void Draw()
    {
        if (IsDisposed) return; Refresh(); if (!IsAvailable || !IsVisible) return;
        var previousContext = wglGetCurrentContext(); var previousDc = wglGetCurrentDC();
        try
        {
            InitializeGl(); if (!wglMakeCurrent(_dc, _context)) throw new InvalidOperationException("WGL make-current failed.");
            SurfaceFrame(); _cube!.Draw(LatestFrame, Info.PixelWidth, Info.PixelHeight);
            if (!SwapBuffers(_dc)) throw new InvalidOperationException("WGL presentation failed.");
        }
        catch (Exception error) { try { ReleaseGl(); } catch { } ReportError(error); }
        finally { wglMakeCurrent(previousDc, previousContext); }
    }
    private void ReleaseGl()
    {
        var previousContext = wglGetCurrentContext(); var previousDc = wglGetCurrentDC();
        var old = _context; _context = 0;
        try { if (old != 0 && wglMakeCurrent(_dc, old)) _cube?.Dispose(); else _cube?.Abandon(); }
        finally
        {
            _cube = null; wglMakeCurrent(0, 0); if (old != 0) wglDeleteContext(old);
            if (_dc != 0 && _view.IsHandleCreated) ReleaseDC(_view.Handle, _dc); _dc = 0;
            if (previousContext != old) wglMakeCurrent(previousDc, previousContext);
        }
    }
    public override void SetFrame(Rect rect)
    { Check(); var s = _view.DeviceDpi / 96d; _view.SetBounds((int)Math.Round(rect.X * s), (int)Math.Round(rect.Y * s), Math.Max(0, (int)Math.Ceiling(rect.Width * s)), Math.Max(0, (int)Math.Ceiling(rect.Height * s))); Refresh(); }
    public override void RequestFrame() { Check(); if (IsAvailable && IsVisible) _view.Invalidate(); }
    public override bool RequestFocus() => !IsDisposed && _view.Focus();
    public override void ReleasePointer() { if (!_view.IsDisposed) _view.Capture = false; }
    protected override void DisposeNative() { _visibility.Dispose(); ReleaseGl(); _view.Dispose(); }
    [StructLayout(LayoutKind.Sequential)] private struct PixelFormat
    { public ushort Size, Version; public uint Flags; public byte PixelType, ColorBits, RedBits, RedShift, GreenBits, GreenShift, BlueBits, BlueShift, AlphaBits, AlphaShift, AccumBits, AccumRedBits, AccumGreenBits, AccumBlueBits, AccumAlphaBits, DepthBits, StencilBits, AuxBuffers, LayerType, Reserved; public uint LayerMask, VisibleMask, DamageMask; }
    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32.dll")] private static extern int ChoosePixelFormat(nint dc, ref PixelFormat p);
    [DllImport("gdi32.dll")] private static extern int GetPixelFormat(nint dc);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetPixelFormat(nint dc, int format, ref PixelFormat p);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SwapBuffers(nint dc);
    [DllImport("opengl32.dll")] private static extern nint wglCreateContext(nint dc);
    [DllImport("opengl32.dll")] private static extern nint wglGetCurrentContext();
    [DllImport("opengl32.dll")] private static extern nint wglGetCurrentDC();
    [DllImport("opengl32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool wglMakeCurrent(nint dc, nint context);
    [DllImport("opengl32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool wglDeleteContext(nint context);
}