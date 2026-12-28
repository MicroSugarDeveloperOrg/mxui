namespace MicroSugar.Mxui.WinForms;

internal sealed class NativeViewFocusAdapter : IViewFocusAdapter
{
    internal static readonly NativeViewFocusAdapter Instance = new();
    public IDisposable? Bind(IView view, IPlatformView platform) => platform.View is System.Windows.Forms.Control control ? new Binding(view, control) : null;
    public bool RequestFocus(IPlatformView platform) => platform.View is System.Windows.Forms.Control { IsDisposed: false } control && control.Focus();
    private sealed class Binding : ViewFocusBinding
    {
        private readonly System.Windows.Forms.Control _control;
        internal Binding(IView view, System.Windows.Forms.Control control) : base(view)
        {
            _control = control; control.GotFocus += Got; control.LostFocus += Left;
            if (control.Focused) Gained();
        }
        private void Got(object? sender, EventArgs args) => Gained();
        private void Left(object? sender, EventArgs args) => Lost();
        protected override void Unsubscribe() { _control.GotFocus -= Got; _control.LostFocus -= Left; }
    }
}
