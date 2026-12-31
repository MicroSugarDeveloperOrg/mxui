using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<Microsoft.UI.Xaml.Controls.TextBox>>;

namespace MicroSugar.Mxui.WinUI;

// programmatic editing of the native text box (TextBoxEditRequest) on the WinUI TextBox.
public partial class TextBoxHandler
{
    private void TextBox_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (!_replacingCommit) VirtualView?.OnSelectionChanged();
    }

    static void MapTextBoxEdit(ITextBoxHander h, ITextBox v, object? args)
    {
        if (args is not TextBoxEditRequest request || h.PlatformView?.View is not { } editor) return;
        switch (request.Operation)
        {
            case TextBoxEditOperation.GetSelection:
                request.Start = editor.SelectionStart; request.Length = editor.SelectionLength;
                request.CaretAtStart = null; // TextBox does not expose the caret side
                break;
            case TextBoxEditOperation.Select: editor.Select(request.Start, request.Length); break;
            case TextBoxEditOperation.ReplaceSelection:
            {
                var start = editor.SelectionStart; var text = request.Text ?? string.Empty;
                // Programmatic text does not go through the length limit typing obeys: apply it here.
                if (editor.MaxLength > 0)
                {
                    var room = Math.Max(0, editor.MaxLength - (editor.Text.Length - editor.SelectionLength));
                    if (text.Length > room) text = text.Substring(0, room > 0 && char.IsHighSurrogate(text[room - 1]) ? room - 1 : room);
                }
                editor.SelectedText = text; // an undoable edit
                editor.Select(Math.Min(start + text.Length, editor.Text.Length), 0);
                break;
            }
            case TextBoxEditOperation.Copy: editor.CopySelectionToClipboard(); request.Result = true; break;
            case TextBoxEditOperation.Cut: editor.CutSelectionToClipboard(); request.Result = true; break;
            case TextBoxEditOperation.Paste: editor.PasteFromClipboard(); request.Result = true; break;
            case TextBoxEditOperation.Undo: request.Result = editor.CanUndo; if (request.Result) editor.Undo(); break;
            case TextBoxEditOperation.Redo: request.Result = editor.CanRedo; if (request.Result) editor.Redo(); break;
            case TextBoxEditOperation.QueryUndo: request.Result = editor.CanUndo; break;
            case TextBoxEditOperation.QueryRedo: request.Result = editor.CanRedo; break;
            default: return;
        }
        request.Handled = true;
    }
}
