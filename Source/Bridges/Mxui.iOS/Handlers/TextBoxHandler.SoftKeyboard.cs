using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<UIKit.UITextField>>;

namespace MicroSugar.Mxui.iOS;

public partial class TextBoxHandler
{
    private UIKit.UITextFieldCondition? _keyboardReturn, _previousKeyboardReturn;
    private void ConnectKeyboardReturn(UIKit.UITextField? editor)
    {
        if (editor is null) return;
        _previousKeyboardReturn = editor.ShouldReturn;
        var weak = new WeakReference<TextBoxHandler>(this);
        editor.ShouldReturn = _keyboardReturn = field =>
        {
            if (!weak.TryGetTarget(out var handler)) return true;
            if (field.MarkedTextRange is null && handler.VirtualView is Input.ITextInputKeyboardOptions { ReturnKey: not (Input.TextInputReturnKey.Default or Input.TextInputReturnKey.Return) } options && handler.VirtualView is Input.ITextInputActionTarget target)
            { target.PerformTextInputAction(options.ReturnKey); return false; }
            return handler._previousKeyboardReturn?.Invoke(field) ?? true;
        };
    }
    private void DisconnectKeyboardReturn(UIKit.UITextField? editor)
    { if (editor is not null && ReferenceEquals(editor.ShouldReturn, _keyboardReturn)) editor.ShouldReturn = _previousKeyboardReturn; _keyboardReturn = _previousKeyboardReturn = null; }
    static void MapSoftwareTextInput(ITextBoxHander h, ITextBox v, object? args)
    {
        if (args is not Input.SoftwareTextInputRequest request || h.PlatformView?.View is not { } editor || h is Input.IKeyboardCompositionSource { IsComposing: true }) return;
        var text = editor.Text ?? string.Empty; var range = editor.SelectedTextRange; var start = range is null ? text.Length : (int)editor.GetOffsetFromPosition(editor.BeginningOfDocument, range.Start); var end = range is null ? start : (int)editor.GetOffsetFromPosition(editor.BeginningOfDocument, range.End);
        request.Apply(v, text, start, end, (value, selectionStart, selectionEnd) => { editor.Text = value; if (editor.Text == value && editor.GetPosition(editor.BeginningOfDocument, selectionStart) is { } a && editor.GetPosition(editor.BeginningOfDocument, selectionEnd) is { } b) editor.SelectedTextRange = editor.GetTextRange(a, b); });
    }
    static void MapUseSystemSoftKeyboard(ITextBoxHander h, ITextBox v)
    {
        if (h.PlatformView?.View is not { } editor) return;
        if (v.IsReadOnly || v is Input.ITextInputKeyboardOptions { UseSystemSoftKeyboard: false }) IOSSoftKeyboard.Suppress(editor); else IOSSoftKeyboard.Reset(editor); if (editor.IsFirstResponder) editor.ReloadInputViews();
    }
    static void MapContentType(ITextBoxHander h, ITextBox v)
    {
        if (h.PlatformView?.View is not { } editor) return;
        IOSTextInputContent.Apply(editor, Input.TextInputMethod.DirectInputFor(v));
        if (editor.IsFirstResponder) editor.ReloadInputViews();
    }
    static void MapReturnKey(ITextBoxHander h, ITextBox v)
    {
        if (h.PlatformView?.View is not { } editor) return;
        editor.ReturnKeyType = ((v as Input.ITextInputKeyboardOptions)?.ReturnKey ?? Input.TextInputReturnKey.Default) switch { Input.TextInputReturnKey.Next => UIKit.UIReturnKeyType.Next, Input.TextInputReturnKey.Search => UIKit.UIReturnKeyType.Search, Input.TextInputReturnKey.Go => UIKit.UIReturnKeyType.Go, Input.TextInputReturnKey.Send => UIKit.UIReturnKeyType.Send, Input.TextInputReturnKey.Done => UIKit.UIReturnKeyType.Done, _ => UIKit.UIReturnKeyType.Default };
    }
}
