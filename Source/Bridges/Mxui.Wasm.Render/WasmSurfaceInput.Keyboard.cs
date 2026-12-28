using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.Wasm.Rendering;
internal sealed partial class WasmSurfaceInput : IRenderSurfaceTextInputKeyboardFeature, IRenderSurfaceTextInputMethodFeature, IRenderSurfaceInitialFocusFeature, IRenderSurfaceTextInputContentFeature
{
    /// <summary>Standard TextInputContentType as the hidden editor's inputmode.</summary>
    public void SetTextInputContentType(TextInputContentType contentType) => RenderInterop.SetTextContentType(_canvas, MicroSugar.Mxui.Wasm.WasmTextInputContent.InputMode(contentType));
    public void SetInputMethodEnabled(bool enabled) => RenderInterop.SetTextInputMethodEnabled(_canvas, enabled);
    public void SuppressInitialFocus() => _initialFocusPending = false;
    private readonly TextInputActionChannel _textActions = new();
    private Action? _keyboardActionCallback;
    public IDisposable BindTextInputAction(Func<bool> action) => _textActions.Bind(action);
    public void SetTextInputKeyboardOptions(TextInputReturnKey key, bool automatic)
    {
        var changed = _textActions.ReturnKey != key || _textActions.UseSystemSoftKeyboard != automatic;
        _textActions.SetOptions(key, automatic);
        RenderInterop.SetTextKeyboardOptions(_canvas, (int)key, automatic, ViewCallbacks.Weak(_keyboardActionCallback ??= () => _textActions.Invoke()));
    }
}
