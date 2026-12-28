namespace MicroSugar.Mxui.GTK;

internal sealed class NativeViewFocusAdapter : IViewFocusAdapter
{
    internal static readonly NativeViewFocusAdapter Instance = new();
    public IDisposable? Bind(IView view, IPlatformView platform) => platform.View is Native.Gtk.Widget widget ? new Binding(view, widget) : null;
    public bool RequestFocus(IPlatformView platform)
    {
        if (platform.View is not Native.Gtk.Widget widget || Native.Abi.gtk_widget_get_can_focus(widget.Handle) == 0) return false;
        Native.Abi.gtk_widget_grab_focus(widget.Handle);
        return Native.Abi.gtk_widget_has_focus(widget.Handle) != 0;
    }
    private sealed class Binding : ViewFocusBinding
    {
        private readonly Native.Gtk.Widget _widget;
        private readonly Native.Gdk.EventSignal _got, _left;
        internal Binding(IView view, Native.Gtk.Widget widget) : base(view)
        {
            _widget = widget;
            Native.GtkThread.Initialize();
            // GtkWindow also receives focus-in when its focused child becomes active.
            // WindowHandler reports activation separately from keyboard focus.
            _got = new(widget.Handle, "focus-in-event", _ =>
            {
                if (widget is not Native.Gtk.Window || Native.Abi.gtk_widget_has_focus(widget.Handle) != 0)
                    Gained();
                return false;
            });
            _left = new(widget.Handle, "focus-out-event", _ => { Lost(); return false; });
            if (Native.Abi.gtk_widget_has_focus(widget.Handle) != 0) Gained();
        }
        protected override void Unsubscribe()
        {
            _got.Disconnect(_widget.LiveHandle);
            _left.Disconnect(_widget.LiveHandle);
        }
    }
}
