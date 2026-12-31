using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.Native.Gtk.Entry>>;

namespace MicroSugar.Mxui.GTK;

public partial class TextBoxHandler
{
    private Native.Gtk.Entry? _keyboardHintEditor;
    private bool _keyboardWasInhibited;
    static void MapSoftwareTextInput(ITextBoxHander h, ITextBox v, object? args)
    {
        if (args is not Input.SoftwareTextInputRequest request || h.PlatformView.View is not { } editor || h is Input.IKeyboardCompositionSource { IsComposing: true }) return;
        var text = editor.Text; if (!editor.GetSelectionBounds(out var a, out var b)) a = b = editor.Position; var start = Input.SoftwareTextInputRequest.Utf16Offset(text, a); var end = Input.SoftwareTextInputRequest.Utf16Offset(text, b);
        var casing = (h as TextBoxHandler)?._casing;
        if (casing is not null) casing.Assigning = true;
        try { request.Apply(v, text, start, end, (value, selectionStart, selectionEnd) => { editor.Text = value; if (editor.Text == value) editor.SelectRegion(Input.SoftwareTextInputRequest.CodePointOffset(value, selectionStart), Input.SoftwareTextInputRequest.CodePointOffset(value, selectionEnd)); }); }
        finally { if (casing is not null) casing.Assigning = false; }
    }
    static void MapUseSystemSoftKeyboard(ITextBoxHander h, ITextBox v)
    {
        if (h.PlatformView.View is not { } editor) return;
        if (h is not TextBoxHandler handler) return;
        const int inhibit = 128; // GTK_INPUT_HINT_INHIBIT_OSK
        if (!ReferenceEquals(handler._keyboardHintEditor, editor))
        { handler._keyboardHintEditor = editor; handler._keyboardWasInhibited = (editor.InputHints & inhibit) != 0; }
        editor.InputHints = v is Input.ITextInputKeyboardOptions { UseSystemSoftKeyboard: false } || handler._keyboardWasInhibited ? editor.InputHints | inhibit : editor.InputHints & ~inhibit;
    }
    static void MapReturnKey(ITextBoxHander h, ITextBox v)
    {
        if (h.PlatformView.View is not { } editor) return;

    }
}
