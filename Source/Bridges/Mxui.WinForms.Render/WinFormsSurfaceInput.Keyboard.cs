using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.WinForms.Rendering;
internal sealed partial class WinFormsSurfaceInput : IRenderSurfaceTextInputKeyboardFeature, IRenderSurfaceTextInputContentFeature, IRenderSurfaceTextInputMethodFeature
{
    private TextInputContentType _contentType;
    private bool _inputMethodEnabled = true;
    /// <summary>Standard InputMethod.IsInputMethodEnabled: IMM off (ImeMode.Disable) and a half-width alphanumeric input scope for TSF.</summary>
    public void SetInputMethodEnabled(bool enabled)
    {
        if (_inputMethodEnabled == enabled) return;
        _inputMethodEnabled = enabled;
        if (!_control.IsDisposed) _control.ImeMode = enabled ? System.Windows.Forms.ImeMode.NoControl : System.Windows.Forms.ImeMode.Disable;
        MicroSugar.Mxui.WinForms.WinFormsInputScope.Apply(_control, TextInputMethod.DirectInput(_contentType, enabled));
    }
    /// <summary>Standard TextInputContentType as the surface window's input scope (touch keyboard layout).</summary>
    public void SetTextInputContentType(TextInputContentType contentType)
    {
        if (_contentType == contentType) return;
        _contentType = contentType; MicroSugar.Mxui.WinForms.WinFormsInputScope.Apply(_control, TextInputMethod.DirectInput(contentType, _inputMethodEnabled));
    }
    private readonly TextInputActionChannel _textActions = new();

    public IDisposable BindTextInputAction(Func<bool> action) => _textActions.Bind(action);
    public void SetTextInputKeyboardOptions(TextInputReturnKey key, bool automatic)
    {
        var changed = _textActions.ReturnKey != key || _textActions.UseSystemSoftKeyboard != automatic;
        _textActions.SetOptions(key, automatic);
        if (changed && !automatic && _control.Focused) Platform.WindowsInputPane.Request(KeyboardWindow, false);
    }
}
