using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.macOS.Rendering;
public sealed partial class MacOSRenderSurfaceHost : IRenderSurfaceTextInputKeyboardFeature, IKeyboardCompositionSource
{
    public bool IsComposing => !_disposed && _textBinding?.Proxy.HasMarkedText == true;
    private readonly TextInputActionChannel _textActions = new();
    public IDisposable BindTextInputAction(Func<bool> action) => _textActions.Bind(action);
    public void SetTextInputKeyboardOptions(TextInputReturnKey key, bool automatic)
    {
        var changed = _textActions.ReturnKey != key || _textActions.UseSystemSoftKeyboard != automatic;
        _textActions.SetOptions(key, automatic);
        // AppKit has no per-editor automatic soft-keyboard switch; action semantics use shared Return routing.
    }
}
