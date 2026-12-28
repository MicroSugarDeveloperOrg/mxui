using System.Runtime.InteropServices.JavaScript;
using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<System.Runtime.InteropServices.JavaScript.JSObject>>;

namespace MicroSugar.Mxui.Wasm;

public partial class TextBoxHandler
{
    private int _selectionHandle;
    private Action? _onSelection;
    private (int, int, bool) _selection;

    private static (int Start, int Length, bool Backward) ReadSelection(JSObject editor)
    {
        var bounds = DomApiInterop.GetTextSelection(editor);
        return ((int)bounds[0], (int)(bounds[1] - bounds[0]), bounds[0] != bounds[1] &&
            DomApiInterop.GetProperty(editor, "selectionDirection") == "backward");
    }

    private void ReportSelection()
    {
        if (PlatformView?.View is not { } editor) return;
        var current = ReadSelection(editor);
        if (_selection == current) return;
        _selection = current;
        (VirtualView as ITextBox)?.OnSelectionChanged();
    }

    private static void MapTextBoxEdit(ITextBoxHander handler, ITextBox view, object? args)
    {
        if (args is not TextBoxEditRequest request || handler.PlatformView?.View is not { } editor) return;
        if (request.Operation == TextBoxEditOperation.GetSelection)
        {
            (request.Start, request.Length, request.CaretAtStart) = ReadSelection(editor);
            request.Handled = true;
            return;
        }
        if (request.Operation == TextBoxEditOperation.Select)
            DomApiInterop.SelectTextRange(editor, request.Start, request.Start + request.Length, request.CaretAtStart == true);
        else
        {
            var command = request.Operation switch
            {
                TextBoxEditOperation.ReplaceSelection => "insertText",
                TextBoxEditOperation.Copy => "copy",
                TextBoxEditOperation.Cut => "cut",
                TextBoxEditOperation.Paste => "paste",
                TextBoxEditOperation.Undo or TextBoxEditOperation.QueryUndo => "undo",
                TextBoxEditOperation.Redo or TextBoxEditOperation.QueryRedo => "redo",
                _ => null
            };
            if (command is null) return;
            var result = DomApiInterop.EditText(editor, command, request.Text ?? string.Empty,
                request.Operation is TextBoxEditOperation.QueryUndo or TextBoxEditOperation.QueryRedo);
            if (result < 0) return;
            request.Result = result == 1;
        }
        request.Handled = true;
        if (handler is TextBoxHandler owner) owner.ReportSelection();
    }
}
