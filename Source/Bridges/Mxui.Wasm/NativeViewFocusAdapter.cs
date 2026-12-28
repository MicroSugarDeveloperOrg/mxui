using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm;

internal sealed class NativeViewFocusAdapter : IViewFocusAdapter
{
    internal static readonly NativeViewFocusAdapter Instance = new();
    public IDisposable? Bind(IView view, IPlatformView platform) => platform.View is JSObject element ? new Binding(view, element) : null;
    public bool RequestFocus(IPlatformView platform)
    {
        if (platform.View is not JSObject { IsDisposed: false } element) return false;
        DomApiInterop.FocusElement(element); return true;
    }
    private sealed class Binding : ViewFocusBinding
    {
        private readonly ViewListeners _listeners = new();

        private readonly Action _got, _lost;
        private readonly int _focus, _blur;
        internal Binding(IView view, JSObject element) : base(view)
        {
            _got = Gained; _lost = Lost;
            _focus = _listeners.On(element, "focus", _got); _blur = _listeners.On(element, "blur", _lost);
        }
        protected override void Unsubscribe() { _listeners.Off(_focus); _listeners.Off(_blur); }
    }
}
