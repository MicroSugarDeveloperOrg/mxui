using Android.Widget;
using Id = global::Android.Resource.Id;
using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<Android.Widget.EditText>>;

namespace MicroSugar.Mxui.Android;

public partial class TextBoxHandler
{
    private sealed class NativeEditor(global::Android.Content.Context context) : EditText(context)
    {
        internal TextBoxHandler? Owner;
        protected override void OnSelectionChanged(int start, int end)
        {
            base.OnSelectionChanged(start, end);
            Owner?.ReportSelection(start, end);
        }
    }

    private (int, int) _selection;
    private void ReportSelection(int start, int end)
    {
        if (start < 0 || end < 0 || _selection == (start, end)) return;
        _selection = (start, end);
        (VirtualView as ITextBox)?.OnSelectionChanged();
    }

    private static void MapTextBoxEdit(ITextBoxHander handler, ITextBox view, object? args)
    {
        if (args is not TextBoxEditRequest request || handler.PlatformView?.View is not { } editor) return;
        int anchor = Math.Max(0, editor.SelectionStart), caret = Math.Max(0, editor.SelectionEnd);
        switch (request.Operation)
        {
            case TextBoxEditOperation.GetSelection:
                request.Start = Math.Min(anchor, caret);
                request.Length = Math.Abs(anchor - caret);
                request.CaretAtStart = caret < anchor;
                break;
            case TextBoxEditOperation.Select:
                int end = request.Start + request.Length;
                if (request.CaretAtStart == true) editor.SetSelection(end, request.Start);
                else editor.SetSelection(request.Start, end);
                break;
            case TextBoxEditOperation.ReplaceSelection:
                if (editor.EditableText is not { } buffer) return;
                // Keep EditText's LengthFilter, text watchers and native undo history.
                var retained = buffer.Length() - Math.Abs(anchor - caret);
                using (var value = new Java.Lang.String(request.Text ?? string.Empty))
                    buffer.Replace(Math.Min(anchor, caret), Math.Max(anchor, caret), value);
                editor.SetSelection(Math.Min(anchor, caret) + buffer.Length() - retained);
                break;
            default:
                var id = request.Operation switch
                {
                    TextBoxEditOperation.Copy => Id.Copy,
                    TextBoxEditOperation.Cut => Id.Cut,
                    TextBoxEditOperation.Paste => Id.Paste,
                    TextBoxEditOperation.Undo => Id.Undo,
                    TextBoxEditOperation.Redo => Id.Redo,
                    _ => 0
                };
                if (id == 0 || !editor.OnTextContextMenuItem(id)) return;
                request.Result = true;
                break;
        }
        request.Handled = true;
        if (handler is TextBoxHandler owner) owner.ReportSelection(editor.SelectionStart, editor.SelectionEnd);
    }
}
