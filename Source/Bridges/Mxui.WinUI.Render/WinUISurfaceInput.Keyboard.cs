using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.WinUI.Rendering;
internal sealed partial class WinUISurfaceInput : IRenderSurfaceTextInputKeyboardFeature, IRenderSurfaceTextInputMethodFeature, IRenderSurfaceInitialFocusFeature, IRenderSurfaceTextInputContentFeature
{
    private TextInputContentType _contentType;
    /// <summary>Standard TextInputContentType as the IME proxy's InputScope (touch keyboard layout).</summary>
    internal bool _inputMethodEnabled = true;
    /// <summary>Standard InputMethod.IsInputMethodEnabled: the IME proxy's input scope becomes half-width alphanumeric.</summary>
    public void SetInputMethodEnabled(bool enabled)
    {
        if (_inputMethodEnabled == enabled) return;
        _inputMethodEnabled = enabled; _textBinding?.ApplyInputScope();
    }
    public void SetTextInputContentType(TextInputContentType contentType)
    {
        if (_contentType == contentType) return;
        _contentType = contentType; _textBinding?.ApplyInputScope();
    }
    public void SuppressInitialFocus() { _initialFocusPending = false; _inputRoot.Loaded -= OnLoadedForInitialFocus; }
    private readonly TextInputActionChannel _textActions = new();

    public IDisposable BindTextInputAction(Func<bool> action) => _textActions.Bind(action);
    public void SetTextInputKeyboardOptions(TextInputReturnKey key, bool automatic)
    {
        var changed = _textActions.ReturnKey != key || _textActions.UseSystemSoftKeyboard != automatic;
        _textActions.SetOptions(key, automatic);
        _textBinding?.SetKeyboardOptions(key, automatic, changed);
    }
}
