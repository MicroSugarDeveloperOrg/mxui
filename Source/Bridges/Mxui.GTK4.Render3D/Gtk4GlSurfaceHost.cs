using MicroSugar.Mxui.Rendering;
using Gtk;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.Rendering.ThreeD.OpenGL;

namespace MicroSugar.Mxui.GTK4.Rendering.ThreeD;

/// <summary>Optional GTK4 GLArea. GDK/GSK owns the framebuffer and presentation.</summary>
public sealed class Gtk4GlSurfaceHost : NativeRender3DSurfaceHost, IGpuMeshDiagnosticsFeature
{
    private readonly GLArea _area;
    private OpenGlCube? _cube;
    private readonly GpuMeshUploadDiagnostics _emptyMeshDiagnostics = new();
    public GpuMeshUploadDiagnostics MeshDiagnostics => _cube?.MeshDiagnostics ?? _emptyMeshDiagnostics;
    private readonly GObject.SignalHandler<Widget> _realize, _unrealize, _map, _unmap;
    private readonly GObject.SignalHandler<GLArea, GLArea.ResizeSignalArgs> _resize;
    private readonly GObject.ReturningSignalHandler<GLArea, GLArea.RenderSignalArgs, bool> _render;
    private readonly GestureClick _click;
    private readonly EventControllerMotion _motion;
    private readonly GObject.SignalHandler<GestureClick, GestureClick.PressedSignalArgs> _press;
    private readonly GObject.SignalHandler<GestureClick, GestureClick.ReleasedSignalArgs> _release;
    private readonly GObject.SignalHandler<Gesture, Gesture.CancelSignalArgs> _cancel;
    private readonly GObject.SignalHandler<EventControllerMotion, EventControllerMotion.MotionSignalArgs> _move;
    public override string Backend => "GTK4 GLArea / native depth viewport (not texture import)";
    public Gtk4GlSurfaceHost()
    {
        _area = GLArea.New(); _area.SetAutoRender(false); _area.SetHasDepthBuffer(true); Gtk4GlContext.Configure(_area);
        PlatformView = new PlatformView<Widget>(_area, _area.Handle.DangerousGetHandle(), Dispose);
        _realize = (_, _) => { Refresh(true); if (Gtk4GlContext.GetError(_area) is { } error) ReportError(error); };
        _unrealize = (_, _) => { _cube?.Abandon(); _cube = null; Refresh(); };
        _map = (_, _) => Refresh(); _unmap = (_, _) => { ReleaseCube(); Refresh(); };
        _resize = (_, _) => Refresh();
        _render = (_, _) =>
        {
            if (IsDisposed) return true;
            try { Refresh(); if (!IsVisible) return true; if (_area.GetError() is not null) throw new NotSupportedException("GDK could not create a GL context."); SurfaceFrame(); (_cube ??= new(_area.GetUseEs())).Draw(LatestFrame, Info.PixelWidth, Info.PixelHeight); }
            catch (Exception error) { _cube?.Dispose(); _cube = null; ReportError(error); }
            return true;
        };
        _area.OnRealize += _realize; _area.OnUnrealize += _unrealize;
        _area.OnMap += _map; _area.OnUnmap += _unmap; _area.OnResize += _resize; _area.OnRender += _render;
        _click = GestureClick.New(); _click.SetButton(1);
        _press = (_, e) => Mouse(e.X, e.Y, PointerPhase.Pressed);
        _release = (_, e) => Mouse(e.X, e.Y, PointerPhase.Released);
        _cancel = (_, _) => Pointer(new(PointerPhase.Cancelled, PointerDeviceType.Mouse));
        _click.OnPressed += _press; _click.OnReleased += _release; _click.OnCancel += _cancel;
        _motion = EventControllerMotion.New(); _move = (_, e) => Mouse(e.X, e.Y, PointerPhase.Moved); _motion.OnMotion += _move;
        _area.AddController(_click); _area.AddController(_motion);
    }
    private void Mouse(double x, double y, PointerPhase phase)
    { var s = GtkViewLayout.GetLogicalToGtkScale(_area); Pointer(new(phase, PointerDeviceType.Mouse) { X = x / s, Y = y / s, Button = MouseButton.Left }); }
    private void Refresh(bool device = false)
    {
        // GLArea allocates its FBO at widget integer scale, even on a fractional-scale surface.
        // Do not substitute the compositor's fractional physical scale for its buffer dimensions.
        if (IsDisposed) return; var dip = GtkViewLayout.GetLogicalToGtkScale(_area); var scale = Math.Max(1, _area.GetScaleFactor()); var w = Math.Max(0, _area.GetWidth()); var h = Math.Max(0, _area.GetHeight());
        UpdateSurface(new(w / dip, h / dip), checked(w * scale), checked(h * scale), dip * scale, _area.GetRealized(), _area.GetMapped(), device);
    }
    public override void SetFrame(Rect rect) { Check(); GtkViewLayout.ApplyFrame(_area, rect); Refresh(); }
    public override void RequestFrame() { Check(); if (IsAvailable && IsVisible) _area.QueueRender(); }
    public override bool RequestFocus() => !IsDisposed && _area.GrabFocus();
    private void ReleaseCube()
    {
        if (_cube is null) return;
        try
        {
            if (_area.GetRealized()) { _area.MakeCurrent(); if (_area.GetError() is null) _cube.Dispose(); else _cube.Abandon(); }
            else _cube.Abandon();
        }
        finally { _cube = null; }
    }
    protected override void DisposeNative()
    {
        _area.OnRealize -= _realize; _area.OnUnrealize -= _unrealize; _area.OnMap -= _map; _area.OnUnmap -= _unmap; _area.OnResize -= _resize; _area.OnRender -= _render;
        _click.OnPressed -= _press; _click.OnReleased -= _release; _click.OnCancel -= _cancel; _motion.OnMotion -= _move;
        _area.RemoveController(_click); _area.RemoveController(_motion); _click.Dispose(); _motion.Dispose();
        try { ReleaseCube(); }
        finally { if (_area.GetParent() is not null) _area.Unparent(); _area.Dispose(); }
    }
}