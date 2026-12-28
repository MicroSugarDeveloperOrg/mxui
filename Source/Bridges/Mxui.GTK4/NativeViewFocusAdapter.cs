namespace MicroSugar.Mxui.GTK4;

internal sealed class NativeViewFocusAdapter : IViewFocusAdapter
{
    internal static readonly NativeViewFocusAdapter Instance = new();
    public IDisposable? Bind(IView view, IPlatformView platform) => platform.View is Gtk.Widget widget ? new Binding(view, widget) : null;
    public bool RequestFocus(IPlatformView platform) => platform.View is Gtk.Widget widget && widget.GrabFocus();
    private sealed class Binding : ViewFocusBinding
    {
        private readonly Gtk.Widget _widget;
        private readonly Gtk.EventControllerFocus _controller;
        private readonly GObject.SignalHandler<Gtk.EventControllerFocus> _enter, _leave;
        internal Binding(IView view, Gtk.Widget widget) : base(view)
        {
            _widget = widget; _controller = Gtk.EventControllerFocus.New();
            // Entry delegates editing to an internal Gtk.Text, so contains-focus is intentional.
            _enter = Gtk4WeakSignal.For<Binding, Gtk.EventControllerFocus>(this, static (binding, controller, _) => { if (binding._widget is Gtk.Entry || controller.GetIsFocus()) binding.Gained(); });
            _leave = Gtk4WeakSignal.For<Binding, Gtk.EventControllerFocus>(this, static (binding, _, _) => binding.Lost());
            _controller.OnEnter += _enter; _controller.OnLeave += _leave; widget.AddController(_controller);
            if (widget is Gtk.Entry ? _controller.ContainsFocus : _controller.GetIsFocus()) Gained();
        }
        protected override void Unsubscribe()
        {
            _controller.OnEnter -= _enter; _controller.OnLeave -= _leave;
            _widget.RemoveController(_controller); _controller.Dispose();
        }
    }
}
