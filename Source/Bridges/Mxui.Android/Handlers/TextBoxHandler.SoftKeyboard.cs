using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<Android.Widget.EditText>>;

namespace MicroSugar.Mxui.Android;

public partial class TextBoxHandler
{
    private global::Android.Widget.EditText? _keyboardActionEditor;
    private global::Android.Views.InputMethods.ImeAction _keyboardDefaultAction;
    private void KeyboardEditorAction(object? sender, global::Android.Widget.TextView.EditorActionEventArgs args)
    {
        if (IsComposing || VirtualView is not Input.ITextInputKeyboardOptions { ReturnKey: not (Input.TextInputReturnKey.Default or Input.TextInputReturnKey.Return) } options || VirtualView is not Input.ITextInputActionTarget target) return;
        args.Handled = true; if (args.Event?.RepeatCount > 0) return;
        target.PerformTextInputAction(options.ReturnKey);
    }
    static void MapSoftwareTextInput(ITextBoxHander h, ITextBox v, object? args)
    {
        if (args is not Input.SoftwareTextInputRequest request || h.PlatformView?.View is not { } editor || h is Input.IKeyboardCompositionSource { IsComposing: true }) return;
        var text = editor.Text ?? string.Empty; var start = Math.Max(0, editor.SelectionStart); var end = Math.Max(0, editor.SelectionEnd);
        request.Apply(v, text, start, end, (value, selectionStart, selectionEnd) => { editor.Text = value; if (editor.Text == value) editor.SetSelection(selectionStart, selectionEnd); });
    }
    static void MapUseSystemSoftKeyboard(ITextBoxHander h, ITextBox v)
    {
        if (h.PlatformView?.View is not { } editor) return;
        if (v is Input.ITextInputKeyboardOptions { UseSystemSoftKeyboard: false }) { AndroidSoftKeyboard.Suppress(editor); if (editor.HasFocus) AndroidSoftKeyboard.Request(editor, false); } else AndroidSoftKeyboard.Reset(editor);
    }
    static void MapReturnKey(ITextBoxHander h, ITextBox v)
    {
        if (h.PlatformView?.View is not { } editor) return;
        if (h is not TextBoxHandler handler) return;
        if (!ReferenceEquals(handler._keyboardActionEditor, editor))
        { handler._keyboardActionEditor = editor; handler._keyboardDefaultAction = (global::Android.Views.InputMethods.ImeAction)((int)editor.ImeOptions & 255); }
        var key = (v as Input.ITextInputKeyboardOptions)?.ReturnKey ?? Input.TextInputReturnKey.Default;
        var action = key switch { Input.TextInputReturnKey.Next => global::Android.Views.InputMethods.ImeAction.Next, Input.TextInputReturnKey.Previous => global::Android.Views.InputMethods.ImeAction.Previous, Input.TextInputReturnKey.Search => global::Android.Views.InputMethods.ImeAction.Search, Input.TextInputReturnKey.Go => global::Android.Views.InputMethods.ImeAction.Go, Input.TextInputReturnKey.Send => global::Android.Views.InputMethods.ImeAction.Send, Input.TextInputReturnKey.Return => global::Android.Views.InputMethods.ImeAction.None, Input.TextInputReturnKey.Default => handler._keyboardDefaultAction, _ => global::Android.Views.InputMethods.ImeAction.Done };
        editor.ImeOptions = (global::Android.Views.InputMethods.ImeAction)(((int)editor.ImeOptions & ~255) | (int)action);
    }
}
