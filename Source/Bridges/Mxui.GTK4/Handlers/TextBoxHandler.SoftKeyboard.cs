using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<Gtk.Entry>>;

namespace MicroSugar.Mxui.GTK4;

public partial class TextBoxHandler
{
    private Gtk.Entry? _keyboardHintEditor;
    private bool _keyboardWasInhibited;
    static void MapSoftwareTextInput(ITextBoxHander h, ITextBox v, object? args)
    {
        if (args is not Input.SoftwareTextInputRequest request || h.PlatformView?.View is not { } editor || h is Input.IKeyboardCompositionSource { IsComposing: true }) return;
        var editable = (Gtk.Editable)editor; var text = editable.GetText(); if (!editable.GetSelectionBounds(out var a, out var b)) a = b = editable.GetPosition(); var start = Input.SoftwareTextInputRequest.Utf16Offset(text, a); var end = Input.SoftwareTextInputRequest.Utf16Offset(text, b);
        var casing = (h as TextBoxHandler)?._casing;
        if (casing is not null) casing.Assigning = true;
        try { request.Apply(v, text, start, end, (value, selectionStart, selectionEnd) => { editable.SetText(value); if (editable.GetText() == value) editable.SelectRegion(Input.SoftwareTextInputRequest.CodePointOffset(value, selectionStart), Input.SoftwareTextInputRequest.CodePointOffset(value, selectionEnd)); }); }
        finally { if (casing is not null) casing.Assigning = false; }
    }
    static void MapUseSystemSoftKeyboard(ITextBoxHander h, ITextBox v)
    {
        if (h.PlatformView?.View is not { } editor) return;
        if (h is not TextBoxHandler handler) return;
        var inhibit = (Gtk.InputHints)128;
        if (!ReferenceEquals(handler._keyboardHintEditor, editor))
        { handler._keyboardHintEditor = editor; handler._keyboardWasInhibited = (editor.InputHints & inhibit) != 0; }
        editor.InputHints = v is Input.ITextInputKeyboardOptions { UseSystemSoftKeyboard: false } || handler._keyboardWasInhibited ? editor.InputHints | inhibit : editor.InputHints & ~inhibit;
    }
    static void MapReturnKey(ITextBoxHander h, ITextBox v)
    {
        if (h.PlatformView?.View is not { } editor) return;

    }
}
