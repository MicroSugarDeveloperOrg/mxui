using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.Android.Rendering;
internal sealed partial class AndroidSurfaceInput : IRenderSurfaceTextInputKeyboardFeature, IRenderSurfaceTextInputMethodFeature, IRenderSurfaceInitialFocusFeature, IRenderSurfaceTextInputContentFeature
{
    private TextInputContentType _contentType;
    /// <summary>Standard TextInputContentType: a change restarts the input connection so the keyboard switches layout.</summary>
    internal bool _inputMethodEnabled = true;
    /// <summary>Standard InputMethod.IsInputMethodEnabled: the editor info asks the keyboard for ASCII input (IME_FLAG_FORCE_ASCII).</summary>
    public void SetInputMethodEnabled(bool enabled)
    {
        if (_inputMethodEnabled == enabled) return;
        _inputMethodEnabled = enabled; _keyboardOptionsPending = true;
        if (_textBinding is { CaretBounds: not null, EditingState.Composition: null } binding) { _keyboardOptionsPending = false; binding.RestartKeyboardOptions(); }
    }
    public void SetTextInputContentType(TextInputContentType contentType)
    {
        if (_contentType == contentType) return;
        _contentType = contentType; _keyboardOptionsPending = true;
        if (_textBinding is { CaretBounds: not null, EditingState.Composition: null } binding) { _keyboardOptionsPending = false; binding.RestartKeyboardOptions(); }
    }
    public void SuppressInitialFocus() => _initialFocusPending = false;
    private readonly TextInputActionChannel _textActions = new();
    private bool _keyboardOptionsPending;

    public IDisposable BindTextInputAction(Func<bool> action) => _textActions.Bind(action);
    public void SetTextInputKeyboardOptions(TextInputReturnKey key, bool automatic)
    {
        var changed = _textActions.ReturnKey != key || _textActions.UseSystemSoftKeyboard != automatic;
        _textActions.SetOptions(key, automatic);
        _keyboardOptionsPending |= changed;
        if (!automatic) SetSoftKeyboardVisible(false);
        if (_keyboardOptionsPending && _textBinding is { CaretBounds: not null, EditingState.Composition: null } binding)
        { _keyboardOptionsPending = false; binding.RestartKeyboardOptions(); }
    }
}
