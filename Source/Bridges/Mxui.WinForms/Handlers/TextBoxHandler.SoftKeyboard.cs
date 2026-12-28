using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<System.Windows.Forms.TextBox>>;

namespace MicroSugar.Mxui.WinForms;

public partial class TextBoxHandler
{
    static void MapSoftwareTextInput(ITextBoxHander h, ITextBox v, object? args)
    {
        if (args is not Input.SoftwareTextInputRequest request || h.PlatformView?.View is not { } editor || h is Input.IKeyboardCompositionSource { IsComposing: true }) return;
        var text = editor.Text; var start = editor.SelectionStart; var end = start + editor.SelectionLength;
        request.Apply(v, text, start, end, (value, selectionStart, selectionEnd) => { editor.Text = value; if (editor.Text == value) editor.Select(selectionStart, selectionEnd - selectionStart); });
    }
    static void MapUseSystemSoftKeyboard(ITextBoxHander h, ITextBox v)
    {
        if (h.PlatformView?.View is not { } editor) return;
        if (v is Input.ITextInputKeyboardOptions { UseSystemSoftKeyboard: false } && editor.Focused) ((Input.ISoftKeyboardController)h).SetSoftKeyboardVisible(false);
    }
    static void MapReturnKey(ITextBoxHander h, ITextBox v)
    {
        if (h.PlatformView?.View is not { } editor) return;

    }
}
