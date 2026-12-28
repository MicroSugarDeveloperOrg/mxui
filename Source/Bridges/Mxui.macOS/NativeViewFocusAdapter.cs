using AppKit;
using Foundation;

namespace MicroSugar.Mxui.macOS;

internal sealed class NativeViewFocusAdapter : IViewFocusAdapter
{
    internal static readonly NativeViewFocusAdapter Instance = new();
    public IDisposable? Bind(IView view, IPlatformView platform) => platform.View is NSTextField field ? new Binding(view, field) : null;
    public bool RequestFocus(IPlatformView platform) => platform.View is NSView { Window: { } window } native && window.MakeFirstResponder(native);
    private sealed class Binding : ViewFocusBinding
    {
        private readonly IDisposable _began, _ended;
        internal Binding(IView view, NSTextField field) : base(view)
        {
            // Notifications coexist with TextBoxHandler's editing delegate. The global center
            // must not retain a discarded binding/page through its callback.
            _began = WeakViewNotification.Observe(NSControl.TextDidBeginEditingNotification,
                this, static (binding, _) => binding.Gained(), field);
            _ended = WeakViewNotification.Observe(NSControl.TextDidEndEditingNotification,
                this, static (binding, _) => binding.Lost(), field);
            if (field.CurrentEditor is not null) Gained();
        }
        protected override void Unsubscribe() { _began.Dispose(); _ended.Dispose(); }
    }
}
