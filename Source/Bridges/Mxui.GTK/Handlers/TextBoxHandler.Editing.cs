using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.Native.Gtk.Entry>>;

namespace MicroSugar.Mxui.GTK;

public partial class TextBoxHandler
{
    private (int Start, int Length, bool Backward) _lastSelection;

    private void ReportSelection(Native.Gtk.Entry entry)
    {
        var current = Read(entry);
        if (current == _lastSelection) return;
        _lastSelection = current;
        (VirtualView as ITextBox)?.OnSelectionChanged();
    }

    private static (int Start, int Length, bool Backward) Read(Native.Gtk.Entry entry)
    {
        var editor = entry;
        var text = editor.Text;
        var caret = editor.Position;
        if (!editor.GetSelectionBounds(out var a, out var b)) a = b = caret;
        int Offset(int index) => Input.SoftwareTextInputRequest.Utf16Offset(text, index);
        var start = Offset(Math.Min(a, b));
        return (start, Offset(Math.Max(a, b)) - start, a != b && caret == Math.Min(a, b));
    }

    private static void MapTextBoxEdit(ITextBoxHander handler, ITextBox view, object? args)
    {
        if (args is not TextBoxEditRequest request || handler.PlatformView.View is not { } entry) return;
        var editor = entry;
        switch (request.Operation)
        {
            case TextBoxEditOperation.GetSelection:
                (request.Start, request.Length, request.CaretAtStart) = Read(entry);
                request.Handled = true;
                return;
            case TextBoxEditOperation.Select:
            {
                var text = editor.Text;
                var start = Input.SoftwareTextInputRequest.CodePointOffset(text, request.Start);
                var end = Input.SoftwareTextInputRequest.CodePointOffset(text, request.Start + request.Length);
                if (request.CaretAtStart == true) editor.SelectRegion(end, start);
                else editor.SelectRegion(start, end);
                break;
            }
            case TextBoxEditOperation.ReplaceSelection:
            {
                var text = editor.Text;
                var (start, length, _) = Read(entry);
                var insert = request.Text ?? string.Empty;
                if (view.MaxLength > 0)
                {
                    var room = Math.Max(0, view.MaxLength - (text.Length - length));
                    if (insert.Length > room)
                        insert = insert.Substring(0, room > 0 && char.IsHighSurrogate(insert[room - 1]) ? room - 1 : room);
                }
                var position = Input.SoftwareTextInputRequest.CodePointOffset(text, start);
                if (length > 0) editor.DeleteSelection();
                if (insert.Length > 0) editor.InsertText(insert, ref position);
                editor.Position = position;
                break;
            }
            case TextBoxEditOperation.Copy: editor.CopyClipboard(); request.Result = true; break;
            case TextBoxEditOperation.Cut: editor.CutClipboard(); request.Result = true; break;
            case TextBoxEditOperation.Paste: editor.PasteClipboard(); request.Result = true; break;

            default: return;
        }
        request.Handled = true;
        if (handler is TextBoxHandler owner) owner.ReportSelection(entry);
    }
}
