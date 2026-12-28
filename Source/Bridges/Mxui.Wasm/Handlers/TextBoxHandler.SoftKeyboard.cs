using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<System.Runtime.InteropServices.JavaScript.JSObject>>;

namespace MicroSugar.Mxui.Wasm;

public partial class TextBoxHandler
{
    static void MapSoftwareTextInput(ITextBoxHander h, ITextBox v, object? args)
    {
        if (args is not Input.SoftwareTextInputRequest request || h.PlatformView?.View is not { } editor || h is Input.IKeyboardCompositionSource { IsComposing: true }) return;
        var text = DomApiInterop.GetProperty(editor, "value"); var selection = DomApiInterop.GetTextSelection(editor); var start = (int)selection[0]; var end = (int)selection[1];
        request.Apply(v, text, start, end, (value, selectionStart, selectionEnd) => { DomApiInterop.SetProperty(editor, "value", value); DomApiInterop.SetTextSelection(editor, selectionStart, selectionEnd); });
    }
    static void MapUseSystemSoftKeyboard(ITextBoxHander h, ITextBox v)
    {
        if (h.PlatformView?.View is not { } editor) return;
        // Standard InputMethod.IsInputMethodEnabled: CSS ime-mode (Firefox; other browsers cannot turn the IME off).
        DomApiInterop.SetStyle(editor, "ime-mode", Input.TextInputMethod.IsEnabled(v) ? "auto" : "disabled");
        DomApiInterop.SetAttribute(editor, "inputmode", v is Input.ITextInputKeyboardOptions { UseSystemSoftKeyboard: false } ? "none" : WasmTextInputContent.InputMode(Input.TextInputMethod.DirectInputFor(v))); DomApiInterop.SetAttribute(editor, "virtualkeyboardpolicy", v is Input.ITextInputKeyboardOptions { UseSystemSoftKeyboard: false } ? "manual" : "auto");
    }
    static void MapReturnKey(ITextBoxHander h, ITextBox v)
    {
        if (h.PlatformView?.View is not { } editor) return;
        DomApiInterop.SetAttribute(editor, "enterkeyhint", ((v as Input.ITextInputKeyboardOptions)?.ReturnKey ?? Input.TextInputReturnKey.Default) switch { Input.TextInputReturnKey.Next => "next", Input.TextInputReturnKey.Previous => "previous", Input.TextInputReturnKey.Search => "search", Input.TextInputReturnKey.Go => "go", Input.TextInputReturnKey.Send => "send", Input.TextInputReturnKey.Done => "done", _ => "enter" });
    }
}
