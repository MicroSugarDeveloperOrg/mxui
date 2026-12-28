using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.GTK4.Rendering;
internal sealed partial class Gtk4SurfaceInput : IRenderSurfaceTextInputKeyboardFeature, IRenderSurfaceTextInputMethodFeature, IRenderSurfaceTextInputContentFeature
{
    private TextInputContentType _contentType;
    /// <summary>Standard TextInputContentType as the IM context input purpose.</summary>
    private bool _inputMethodEnabled = true;
    /// <summary>Standard InputMethod.IsInputMethodEnabled as the IM context purpose (alphabetic input): a hint the input method
    /// honours as it supports; the context itself stays connected so plain typing keeps committing text.</summary>
    public void SetInputMethodEnabled(bool enabled)
    {
        if (_inputMethodEnabled == enabled) return;
        _inputMethodEnabled = enabled; _textBinding?.SetContentType(TextInputMethod.DirectInput(_contentType, enabled));
    }
    public void SetTextInputContentType(TextInputContentType contentType)
    {
        if (_contentType == contentType) return;
        _contentType = contentType; _textBinding?.SetContentType(TextInputMethod.DirectInput(contentType, _inputMethodEnabled));
    }
    private readonly TextInputActionChannel _textActions = new();

    public IDisposable BindTextInputAction(Func<bool> action) => _textActions.Bind(action);
    public void SetTextInputKeyboardOptions(TextInputReturnKey key, bool automatic)
    {
        var changed = _textActions.ReturnKey != key || _textActions.UseSystemSoftKeyboard != automatic;
        _textActions.SetOptions(key, automatic);
        _textBinding?.SetAutomaticKeyboard(automatic);
    }
}
