using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.Rendering.ThreeD.OpenGL;

namespace MicroSugar.Mxui.GTK.Rendering.ThreeD;

/// <summary>Optional GTK3 GLArea. GDK owns context/framebuffer and clips/composites the widget.
/// Only render into the current GLArea target; never bind framebuffer zero or swap GDK buffers.</summary>
public sealed class GtkGlSurfaceHost : NativeRender3DSurfaceHost, IGpuMeshDiagnosticsFeature
{
    private readonly GtkGlViewport _area;
    private OpenGlCube? _cube;
    private readonly GpuMeshUploadDiagnostics _emptyMeshDiagnostics = new();
    public GpuMeshUploadDiagnostics MeshDiagnostics => _cube?.MeshDiagnostics ?? _emptyMeshDiagnostics;
    public override string Backend => "GTK3 GLArea / native depth viewport (not texture import)";
    public GtkGlSurfaceHost()
    {
        _area = new GtkGlViewport(depth: true, alpha: false, Realized, Unrealized, Changed, () => Refresh(), Render, Mouse);
        PlatformView = _area.Platform(Dispose);
    }
    private void Mouse(double x, double y, PointerPhase phase)
    { var s = _area.LogicalScale; Pointer(new(phase, PointerDeviceType.Mouse) { X = x / s, Y = y / s, Button = MouseButton.Left }); }
    private void Realized() => Refresh(true);
    private void Unrealized() { _cube?.Abandon(); _cube = null; Refresh(); }
    private void Changed() { if (!_area.IsMapped) ReleaseCube(); Refresh(); }
    private void Refresh(bool device = false)
    {
        if (IsDisposed) return; var size = _area.Allocation; var dip = _area.LogicalScale; var scale = _area.DeviceScale;
        UpdateSurface(new(Math.Max(0, size.Width) / dip, Math.Max(0, size.Height) / dip), Math.Max(0, (int)Math.Ceiling(size.Width * scale)), Math.Max(0, (int)Math.Ceiling(size.Height * scale)), dip * scale, _area.IsRealized, _area.IsMapped, device);
    }
    private void Render()
    {
        if (IsDisposed) return;
        try { Refresh(); if (!IsVisible) return; if (Native.Abi.gtk_gl_area_get_error(_area.Handle) != IntPtr.Zero) throw new NotSupportedException("GDK could not create a GL context."); SurfaceFrame(); (_cube ??= new()).Draw(LatestFrame, Info.PixelWidth, Info.PixelHeight); }
        catch (Exception error) { _cube?.Dispose(); _cube = null; ReportError(error); }
    }
    public override void SetFrame(Rect rect) { Check(); _area.ApplyFrame(rect); Refresh(); }
    public override void RequestFrame() { Check(); if (IsAvailable && IsVisible) Native.Abi.gtk_gl_area_queue_render(_area.Handle); }
    public override bool RequestFocus() { if (IsDisposed) return false; return _area.RequestFocus(); }
    private void ReleaseCube()
    {
        if (_cube is null) return;
        try
        {
            if (_area.IsRealized) { if (Native.Gtk.GlArea.MakeCurrent(_area.Handle)) _cube.Dispose(); else _cube.Abandon(); }
            else _cube.Abandon();
        }
        finally { _cube = null; }
    }
    protected override void DisposeNative()
    {
        _area.Disconnect();
        try { ReleaseCube(); }
        finally { _area.Dispose(); }
    }
}