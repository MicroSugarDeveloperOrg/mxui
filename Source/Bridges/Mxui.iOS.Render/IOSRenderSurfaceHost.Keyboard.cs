using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.iOS.Rendering;
public sealed partial class IOSRenderSurfaceHost : IRenderSurfaceTextInputKeyboardFeature, IRenderSurfaceTextInputMethodFeature, IKeyboardCompositionSource, IRenderSurfaceTextInputContentFeature
{
    private TextInputContentType _contentType;
    private bool _inputMethodEnabled = true;
    // Standard InputMethod.IsInputMethodEnabled: free-text editors take the ASCII-capable keyboard while it is off.
    internal TextInputContentType EffectiveContentType => TextInputMethod.DirectInput(_contentType, _inputMethodEnabled);
    public void SetInputMethodEnabled(bool enabled)
    {
        if (_inputMethodEnabled == enabled) return;
        _inputMethodEnabled = enabled;
        if (_textBinding is { } binding) ApplyContentType(binding);
    }
    private void ApplyContentType(TextBinding binding)
    {
        MicroSugar.Mxui.iOS.IOSTextInputContent.Apply(binding.Proxy, EffectiveContentType); MicroSugar.Mxui.iOS.IOSTextInputContent.Apply(binding.Document, EffectiveContentType);
        if (binding.Responder.IsFirstResponder && binding.Proxy.MarkedTextRange is null && binding.Document.MarkedTextRange is null) binding.Responder.ReloadInputViews();
    }
    /// <summary>Standard TextInputContentType: keyboard layout and AutoFill kind of both input objects; reloads the keyboard.</summary>
    public void SetTextInputContentType(TextInputContentType contentType)
    {
        if (_contentType == contentType) return;
        _contentType = contentType;
        if (_textBinding is not { } binding) return;
        ApplyContentType(binding);
    }
    public bool IsComposing => !_disposed && _textBinding?.IsComposing == true;
    private readonly TextInputActionChannel _textActions = new();
    public IDisposable BindTextInputAction(Func<bool> action) => _textActions.Bind(action);
    public void SetTextInputKeyboardOptions(TextInputReturnKey key, bool automatic)
    {
        var changed = _textActions.ReturnKey != key || _textActions.UseSystemSoftKeyboard != automatic;
        _textActions.SetOptions(key, automatic);
        if (_textBinding is { } binding)
        {
            var native = key switch { TextInputReturnKey.Next => UIKit.UIReturnKeyType.Next, TextInputReturnKey.Search => UIKit.UIReturnKeyType.Search, TextInputReturnKey.Go => UIKit.UIReturnKeyType.Go, TextInputReturnKey.Send => UIKit.UIReturnKeyType.Send, TextInputReturnKey.Done => UIKit.UIReturnKeyType.Done, _ => UIKit.UIReturnKeyType.Default };
            binding.Proxy.ReturnKeyType = native; binding.Document.ReturnKeyType = native;
            if (!automatic) { IOSSoftKeyboard.Suppress(binding.Proxy); IOSSoftKeyboard.Suppress(binding.Document); }
            else if (changed) { IOSSoftKeyboard.Reset(binding.Proxy); IOSSoftKeyboard.Reset(binding.Document); }
            if (changed && binding.Responder.IsFirstResponder && binding.Proxy.MarkedTextRange is null && binding.Document.MarkedTextRange is null) binding.Responder.ReloadInputViews();
        }
    }
}
