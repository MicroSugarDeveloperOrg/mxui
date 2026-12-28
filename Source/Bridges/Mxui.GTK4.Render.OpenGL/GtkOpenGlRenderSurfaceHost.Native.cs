using Gtk;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK4.Rendering.OpenGL;

public sealed partial class GtkOpenGlRenderSurfaceHost
{
    private Overlay? _outer;
    private GLArea? _area;
    private readonly Gtk4OwnedSignals _signals = new();
    private GObject.SignalHandler<Widget>? _realize, _unrealize, _map, _unmap;
    private GObject.SignalHandler<GLArea, GLArea.ResizeSignalArgs>? _resize;
    private GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs>? _notify;
    private GObject.ReturningSignalHandler<GLArea, GLArea.RenderSignalArgs, bool>? _render;
    private void InitializeNative()
    {
        _host = new Gtk4RenderSurfaceHost(); _outer = (Overlay)((PlatformView<Widget>)_host.PlatformView).View!;
        _area = GLArea.New(); _area.SetAutoRender(false); _area.SetHasDepthBuffer(false); Gtk4GlContext.Configure(_area);
        _area.SetHalign(Align.Fill); _area.SetValign(Align.Fill); _area.SetHexpand(true); _area.SetVexpand(true); _area.SetCanTarget(false); _area.SetFocusable(false);
        _outer.AddOverlay(_area); _outer.SetMeasureOverlay(_area, false);
        _realize = (_, _) => NativeRealized();
        _unrealize = (_, _) => NativeLost(); _map = (_, _) => Refresh(); _unmap = (_, _) => Refresh();
        _resize = (_, _) => Refresh();
        _notify = (_, args) =>
        {
            if (_thread != Environment.CurrentManagedThreadId) throw OffThread($"GLArea notify::{args.Pspec.GetName()}");
            Refresh();
        };
        _render = (_, _) =>
        {
            using var nativePhase = Gtk4NativeDrawingPhase.Enter();
            RenderNative(); return true;
        };
        // GTK holds the connected handlers; this host holds the real ones.
        _realize = _signals.Weak(_realize); _unrealize = _signals.Weak(_unrealize); _map = _signals.Weak(_map); _unmap = _signals.Weak(_unmap);
        _resize = _signals.Weak(_resize); _notify = _signals.Weak(_notify); _render = _signals.Weak(_render);
        _area.OnRealize += _realize; _area.OnUnrealize += _unrealize; _area.OnMap += _map; _area.OnUnmap += _unmap;
        _area.OnResize += _resize; _area.OnNotify += _notify; _area.OnRender += _render;
        PlatformView = new PlatformView<Widget>(_outer, _outer.Handle.DangerousGetHandle(), Dispose); _area.SetVisible(true);
    }
    /// <summary>Reports whether the current context uses the OpenGL ES API.</summary>
    public bool UsesOpenGles => _area?.GetUseEs() == true;
    private IGlDrawingBackend CreateNativeBackend(long maximumTextureBytes) => UsesOpenGles
        ? new MicroSugar.Mxui.Rendering.OpenGLES.OpenGlDrawingBackend(maximumTextureBytes: maximumTextureBytes)
        : new MicroSugar.Mxui.Rendering.OpenGL.OpenGlDrawingBackend(maximumTextureBytes: maximumTextureBytes);
    private NotSupportedException? NativeContextError() => _area is null ? null : Gtk4GlContext.GetError(_area);
    private RenderSurfaceInfo ReadNativeInfo(out bool available, out bool visible)
    {
        available = _area?.GetRealized() == true && _host.Surface.IsAvailable; visible = _area?.GetMapped() == true && _host.IsVisible;
        if (_area is null) return new(Size.Zero, 0, 0, 1, 0);
        // GTK GLArea allocates integer-scale buffers. The fractional compositor
        // surface scale must not be substituted for these framebuffer dimensions.
        var dip = GtkViewLayout.GetLogicalToGtkScale(_area); var scale = Math.Max(1, _area.GetScaleFactor());
        var width = Math.Max(0, _area.GetWidth()); var height = Math.Max(0, _area.GetHeight());
        return new(new Size(width / dip, height / dip), checked(width * scale), checked(height * scale), dip * scale, 0);
    }
    private void SetNativeFrame(Rect rect) => _host.SetFrame(rect);
    private void RetireNativeInput() => ((Gtk4RenderSurfaceHost)_host).RetireNativeInput();
    private void QueueNativeRender() => _area!.QueueRender();
    private uint DeferNativeRender(Func<bool> callback) => GLib.Functions.IdleAdd(200, () => callback());
    private void RemoveDeferredNativeRender(uint source) => GLib.Functions.SourceRemove(source);
    private void ScheduleNativeSemantics() => ((Gtk4RenderSurfaceHost)_host).ScheduleSemanticUpdate();
    private bool TryMakeCurrent()
    {
        if (_area?.GetRealized() != true) return false;
        _area.MakeCurrent(); return _area.GetError() is null;
    }
    private void MakeCurrentOrThrow() { if (!TryMakeCurrent()) throw new NotSupportedException("GTK4 could not make the GLArea context current."); }
    private void DetachNative()
    {
        if (_area is null) return;
        Gtk4RetiredWidgets.Retire(_area);
        _area.OnRealize -= _realize!; _area.OnUnrealize -= _unrealize!; _area.OnMap -= _map!; _area.OnUnmap -= _unmap!;
        _area.OnResize -= _resize!; _area.OnNotify -= _notify!; _area.OnRender -= _render!;
        if (_area.GetParent() is not null) _outer?.RemoveOverlay(_area);
    }
    private void DisposeNative() => _area?.Dispose();
}
