using System.Runtime.InteropServices;
using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<Gtk.Entry>>;

namespace MicroSugar.Mxui.GTK4;

public partial class TextBoxHandler
{
    private (int Start, int Length, bool Backward) _lastSelection;

    private void SelectionNotify(GObject.Object sender, GObject.Object.NotifySignalArgs args)
    {
        if (args.Pspec?.GetName() is "cursor-position" or "selection-bound" && sender is Gtk.Entry entry)
            ReportSelection(entry);
    }

    private void ReportSelection(Gtk.Entry entry)
    {
        var current = Read(entry);
        if (current == _lastSelection) return;
        _lastSelection = current;
        (VirtualView as ITextBox)?.OnSelectionChanged();
    }

    private static (int Start, int Length, bool Backward) Read(Gtk.Entry entry)
    {
        var editor = (Gtk.Editable)entry;
        var text = editor.GetText();
        var caret = (editor.GetDelegate() as Gtk.Text)?.CursorPosition ?? editor.GetPosition();
        if (!editor.GetSelectionBounds(out var a, out var b)) a = b = caret;
        int Offset(int index) => Input.SoftwareTextInputRequest.Utf16Offset(text, index);
        var start = Offset(Math.Min(a, b));
        return (start, Offset(Math.Max(a, b)) - start, a != b && caret == Math.Min(a, b));
    }

    private static void MapTextBoxEdit(ITextBoxHander handler, ITextBox view, object? args)
    {
        if (args is not TextBoxEditRequest request || handler.PlatformView?.View is not { } entry) return;
        var editor = (Gtk.Editable)entry;
        switch (request.Operation)
        {
            case TextBoxEditOperation.GetSelection:
                (request.Start, request.Length, request.CaretAtStart) = Read(entry);
                request.Handled = true;
                return;
            case TextBoxEditOperation.Select:
            {
                var text = editor.GetText();
                var start = Input.SoftwareTextInputRequest.CodePointOffset(text, request.Start);
                var end = Input.SoftwareTextInputRequest.CodePointOffset(text, request.Start + request.Length);
                if (request.CaretAtStart == true) editor.SelectRegion(end, start);
                else editor.SelectRegion(start, end);
                break;
            }
            case TextBoxEditOperation.ReplaceSelection:
            {
                var text = editor.GetText();
                var (start, length, _) = Read(entry);
                var insert = request.Text ?? string.Empty;
                if (view.MaxLength > 0)
                {
                    var room = Math.Max(0, view.MaxLength - (text.Length - length));
                    if (insert.Length > room)
                        insert = insert.Substring(0, room > 0 && char.IsHighSurrogate(insert[room - 1]) ? room - 1 : room);
                }
                if (editor.GetDelegate() is not Gtk.Text field) return;
                // GtkEditable.DeleteSelection/InsertText bypass GtkText's undo history.
                // Native action signals retain the same two edits as delete then insert.
                if (length > 0)
                    EmitEdit(field, Gtk.Text.DeleteFromCursorSignal.Id, new GObject.Value((Enum)Gtk.DeleteType.Chars), new GObject.Value(1));
                if (insert.Length > 0)
                    EmitEdit(field, Gtk.Text.InsertAtCursorSignal.Id, new GObject.Value(insert));
                break;
            }
            case TextBoxEditOperation.Copy:
            case TextBoxEditOperation.Cut:
            case TextBoxEditOperation.Paste:
            case TextBoxEditOperation.Undo:
            case TextBoxEditOperation.Redo:
                if (editor.GetDelegate() is not Gtk.Text target) return;
                var action = request.Operation switch
                {
                    TextBoxEditOperation.Copy => "clipboard.copy",
                    TextBoxEditOperation.Cut => "clipboard.cut",
                    TextBoxEditOperation.Paste => "clipboard.paste",
                    TextBoxEditOperation.Undo => "text.undo",
                    _ => "text.redo"
                };
                var filter = (handler as TextBoxHandler)?._casing;
                var previous = filter?.Replaying ?? false;
                if (filter != null && request.Operation is TextBoxEditOperation.Undo or TextBoxEditOperation.Redo)
                    filter.Replaying = true;
                try { if (!target.ActivateAction(action, null)) return; }
                finally { if (filter != null) filter.Replaying = previous; }
                request.Result = true;
                break;

            default: return;
        }
        request.Handled = true;
        if (handler is TextBoxHandler owner) owner.ReportSelection(entry);
    }

    // GirCore binds these signals for subscription only. Use the non-variadic API
    // so the same code works across native calling conventions.
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void EmitSignal(ref GObject.Internal.ValueData values, uint signal, uint detail, nint result);

    private static class Signals
    {
        internal static readonly EmitSignal Emit = Marshal.GetDelegateForFunctionPointer<EmitSignal>(
            NativeLibrary.GetExport(NativeLibrary.Load(OperatingSystem.IsWindows() ? "libgobject-2.0-0.dll" :
                OperatingSystem.IsMacOS() ? "libgobject-2.0.0.dylib" : "libgobject-2.0.so.0"), "g_signal_emitv"));
    }

    private static void EmitEdit(Gtk.Text field, uint signal, GObject.Value argument, GObject.Value? count = null)
    {
        using var instance = new GObject.Value(field);
        using (argument)
        using (count)
        {
            Span<GObject.Internal.ValueData> values = stackalloc GObject.Internal.ValueData[3];
            values[0] = Data(instance);
            values[1] = Data(argument);
            if (count != null) values[2] = Data(count);
            Signals.Emit(ref values[0], signal, 0, 0);
        }
        static GObject.Internal.ValueData Data(GObject.Value value) =>
            Marshal.PtrToStructure<GObject.Internal.ValueData>(value.Handle.DangerousGetHandle());
    }
}
