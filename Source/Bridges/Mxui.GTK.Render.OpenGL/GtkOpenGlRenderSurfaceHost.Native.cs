global using Gtk = MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.OpenGL;

namespace MicroSugar.Mxui.GTK.Rendering.OpenGL;

public sealed partial class GtkOpenGlRenderSurfaceHost
{
    private Native.Gtk.SurfaceWidget? _nativeArea;
    private Widget? _area;
    private Native.Gtk.SurfaceSignals? _signals;
    private Native.Gtk.RenderSignal? _renderSignal;
    private void InitializeNative()
    {
        Native.GtkThread.Initialize();
        _nativeArea = new Native.Gtk.SurfaceWidget(true);
        _area = _nativeArea;
        Native.Abi.gtk_widget_set_hexpand(_area.Handle, 1);
        Native.Abi.gtk_widget_set_vexpand(_area.Handle, 1);
        Native.Abi.gtk_widget_set_halign(_area.Handle, 0); // GTK_ALIGN_FILL
        Native.Abi.gtk_widget_set_valign(_area.Handle, 0);
        Native.Abi.gtk_widget_set_can_focus(_area.Handle, 0);
        _host = new GtkRenderSurfaceHost(_area);
        _nativeArea.Accessible = () => ((GtkRenderSurfaceHost)_host).GetSemanticAccessible().Handle;
        Native.Gtk.GlArea.Configure(_area.Handle, depth: false, alpha: true);
        _signals = new Native.Gtk.SurfaceSignals(_area.Handle, Changed, Realized, NativeLost, Changed);
        _renderSignal = new Native.Gtk.RenderSignal(_area.Handle, Render);
        // Expose the input host's Overlay wrapper (it contains this GLArea) so native overlay slots
        // can stack above the GL surface.
        var outer = ((PlatformView<Widget>)_host.PlatformView).View!;
        PlatformView = new PlatformView<Widget>(outer, outer.Handle, Dispose);
        Native.Abi.gtk_widget_show(_area.Handle);
    }
    /// <summary>Reports whether the current context uses the OpenGL ES API.</summary>
    public bool UsesOpenGles => false;
    private static IGlDrawingBackend CreateNativeBackend(long maximumTextureBytes) => new OpenGlDrawingBackend(maximumTextureBytes: maximumTextureBytes);
    private static NotSupportedException? NativeContextError() => null;
    private void Realized() => NativeRealized();
    private void Changed() => Refresh();
    private void Render() { RenderNative(); }
    private RenderSurfaceInfo ReadNativeInfo(out bool available, out bool visible)
    {
        available = _area != null && Native.Abi.gtk_widget_get_realized(_area.Handle) != 0 && _host.Surface.IsAvailable;
        visible = _area != null && Native.Abi.gtk_widget_get_mapped(_area.Handle) != 0 && _host.IsVisible;
        if (_area is null) return new(Size.Zero, 0, 0, 1, 0);
        var allocation = Native.Gtk.Allocation.Size(_area.Handle); var dip = GtkViewLayout.GetLogicalToGtkScale(_area); var scale = GtkViewLayout.GetGtkToDeviceScale(_area);
        var width = Math.Max(0, allocation.Width); var height = Math.Max(0, allocation.Height);
        return new(new Size(width / dip, height / dip), checked((int)Math.Ceiling(width * scale)), checked((int)Math.Ceiling(height * scale)), dip * scale, 0);
    }
    private void SetNativeFrame(Rect rect) => _host.SetFrame(rect);
    private void QueueNativeRender() => Native.Abi.gtk_gl_area_queue_render(_area!.Handle);
    private uint DeferNativeRender(Func<bool> callback) => Native.MainLoop.Idle(() => callback());
    private void RemoveDeferredNativeRender(uint source) => Native.MainLoop.Remove(source);
    private void ScheduleNativeSemantics() => ((GtkRenderSurfaceHost)_host).ScheduleSemanticUpdate();
    private bool TryMakeCurrent()
    {
        if (_area == null || Native.Abi.gtk_widget_get_realized(_area.Handle) == 0) return false;
        return Native.Gtk.GlArea.MakeCurrent(_area.Handle);
    }
    private void MakeCurrentOrThrow() { if (!TryMakeCurrent()) throw new NotSupportedException("GTK3 could not make the GLArea context current."); }
    private void DetachNative()
    {
        if (_area is null) return;
        _nativeArea?.Detach();

        _signals?.Dispose();
        _signals = null;
        _renderSignal?.Disconnect(_area.Handle);
        _renderSignal = null;
        var parent = Native.Abi.gtk_widget_get_parent(_area.Handle);
        if (parent != IntPtr.Zero) Native.Abi.gtk_container_remove(parent, _area.Handle);
    }
    private void DisposeNative()
    {
        DrawingSessionCleanup.Run(() => _nativeArea?.Detach(), () => { if (_area != null && _area.Handle != IntPtr.Zero) Native.Abi.gtk_widget_destroy(_area.Handle); }, () => _nativeArea?.Dispose());
    }
}
