using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<AppKit.NSTextField>>;

namespace MicroSugar.Mxui.macOS;

public partial class TextBoxHandler
{
    static void MapSoftwareTextInput(ITextBoxHander h, ITextBox v, object? args)
    {
        if (args is not Input.SoftwareTextInputRequest request || h.PlatformView?.View is not { } editor || h is Input.IKeyboardCompositionSource { IsComposing: true }) return;
        var text = editor.StringValue; var selection = (editor.CurrentEditor as AppKit.NSTextView)?.SelectedRange; var start = selection is null ? text.Length : (int)selection.Value.Location; var end = selection is null ? start : start + (int)selection.Value.Length;
        request.Apply(v, text, start, end, (value, selectionStart, selectionEnd) => { editor.StringValue = value; if (editor.CurrentEditor is AppKit.NSTextView active && editor.StringValue == value) { active.Value = value; active.SelectedRange = new Foundation.NSRange(selectionStart, selectionEnd - selectionStart); } });
    }
    static void MapUseSystemSoftKeyboard(ITextBoxHander h, ITextBox v)
    {
        if (h.PlatformView?.View is not { } editor) return;
        // AppKit has no per-editor automatic system soft-keyboard switch.
    }
    static void MapReturnKey(ITextBoxHander h, ITextBox v)
    {
        if (h.PlatformView?.View is not { } editor) return;

    }
}
