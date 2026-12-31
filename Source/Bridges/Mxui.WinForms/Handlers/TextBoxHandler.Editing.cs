using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<System.Windows.Forms.TextBox>>;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

// programmatic editing of the native text box (TextBoxEditRequest) on the Win32 edit control.
public partial class TextBoxHandler
{
    private (int Start, int Length) _reportedSelection;

    private void ReportSelection()
    {
        if (PlatformView?.View is not { IsDisposed: false, IsHandleCreated: true } editor || VirtualView is not { } view) return;
        var current = (editor.SelectionStart, editor.SelectionLength);
        if (current == _reportedSelection) return;
        _reportedSelection = current;
        view.OnSelectionChanged();
    }

    private static void ReplaceSelection(System.Windows.Forms.TextBox editor, string text)
    {
        // EM_REPLACESEL keeps the edit in the undo buffer but ignores the length limit that typing obeys.
        if (editor.MaxLength > 0)
        {
            var room = Math.Max(0, editor.MaxLength - (editor.TextLength - editor.SelectionLength));
            if (text.Length > room) text = text.Substring(0, room > 0 && char.IsHighSurrogate(text[room - 1]) ? room - 1 : room);
        }
        editor.Paste(text);
    }

    static void MapTextBoxEdit(ITextBoxHander h, ITextBox v, object? args)
    {
        if (args is not TextBoxEditRequest request || h.PlatformView?.View is not { IsDisposed: false } editor) return;
        switch (request.Operation)
        {
            case TextBoxEditOperation.GetSelection:
                request.Start = editor.SelectionStart; request.Length = editor.SelectionLength;
                request.CaretAtStart = null; // the edit control does not report the caret side
                break;
            case TextBoxEditOperation.Select:
                // EM_SETSEL puts the caret at its second argument: pass the end first to leave it at the start.
                var end = request.Start + request.Length;
                if (editor.IsHandleCreated)
                {
                    if (request.CaretAtStart == true) SendMessage(editor.Handle, 0x00B1, end, request.Start);
                    else SendMessage(editor.Handle, 0x00B1, request.Start, end);
                    SendMessage(editor.Handle, 0x00B7, 0, 0); // EM_SCROLLCARET
                }
                else editor.Select(request.Start, request.Length);
                break;
            case TextBoxEditOperation.ReplaceSelection:
            {
                ReplaceSelection(editor, request.Text ?? string.Empty);
                break;
            }
            case TextBoxEditOperation.Copy: editor.Copy(); request.Result = true; break;
            case TextBoxEditOperation.Cut: editor.Cut(); request.Result = true; break;
            case TextBoxEditOperation.Paste: editor.Paste(); request.Result = true; break;
            case TextBoxEditOperation.Undo: request.Result = editor.CanUndo; if (request.Result) editor.Undo(); break;
            case TextBoxEditOperation.QueryUndo: request.Result = editor.CanUndo; break;
            default: return; // Redo: the Win32 edit control has a single-level undo only.
        }
        request.Handled = true;
        if (h is TextBoxHandler handler) handler.ReportSelection();
    }

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint hWnd, int msg, nint wParam, nint lParam);
}
