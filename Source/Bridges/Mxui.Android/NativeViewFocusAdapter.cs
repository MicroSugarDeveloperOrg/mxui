namespace MicroSugar.Mxui.Android;

internal sealed class NativeViewFocusAdapter : IViewFocusAdapter
{
    internal static readonly NativeViewFocusAdapter Instance = new();
    public IDisposable? Bind(IView view, IPlatformView platform) => platform.View is global::Android.Views.View native ? new Binding(view, native) : null;
    public bool RequestFocus(IPlatformView platform) => platform.View is global::Android.Views.View native && native.RequestFocus();
    private sealed class Binding : ViewFocusBinding
    {
        private readonly global::Android.Views.View _native;
        internal Binding(IView view, global::Android.Views.View native) : base(view)
        {
            _native = native; native.FocusChange += Changed; if (native.HasFocus) Gained();
        }
        private void Changed(object? sender, global::Android.Views.View.FocusChangeEventArgs args) { if (args.HasFocus) Gained(); else Lost(); }
        protected override void Unsubscribe() => _native.FocusChange -= Changed;
    }
}
