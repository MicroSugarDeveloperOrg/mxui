using UIKit;

namespace MicroSugar.Mxui.iOS;

internal sealed class NativeViewFocusAdapter : IViewFocusAdapter
{
    internal static readonly NativeViewFocusAdapter Instance = new();
    public IDisposable? Bind(IView view, IPlatformView platform) => platform.View is UITextField field ? new Binding(view, field) : null;
    public bool RequestFocus(IPlatformView platform) => platform.View is UIView native && native.BecomeFirstResponder();
    private sealed class Binding : ViewFocusBinding
    {
        private readonly UITextField _field;
        internal Binding(IView view, UITextField field) : base(view)
        {
            _field = field; field.EditingDidBegin += Got; field.EditingDidEnd += Left;
            if (field.IsFirstResponder) Gained();
        }
        private void Got(object? sender, EventArgs args) => Gained();
        private void Left(object? sender, EventArgs args) => Lost();
        protected override void Unsubscribe() { _field.EditingDidBegin -= Got; _field.EditingDidEnd -= Left; }
    }
}
