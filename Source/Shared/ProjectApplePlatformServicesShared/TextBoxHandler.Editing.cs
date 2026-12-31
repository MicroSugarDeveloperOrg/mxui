using Foundation;
using MicroSugar.Mxui.Input;
#if IOS
using UIKit;
using Editor = UIKit.UITextField;
using Field = UIKit.UITextField;
namespace MicroSugar.Mxui.iOS;
#else
using AppKit;
using Editor = AppKit.NSTextView;
using Field = AppKit.NSTextField;
namespace MicroSugar.Mxui.macOS;
#endif

public partial class TextBoxHandler
{
    private (int Start, int Length, bool? AtStart) _reportedSelection;

    private CharacterCasing _casing;
    private (int Start, int Length) _replacement;

    private static void MapCasing(IViewHandler<ITextBox, PlatformView<Field>> handler, ITextBox view)
    {
        if (handler is TextBoxHandler owner)
            owner._casing = (view as ITextInputCasing)?.CharacterCasing ?? CharacterCasing.Normal;
    }

    // Preserve the actual marked range, even when the IME commits the same text.
    // Only the value reported to the model is cased while the IME owns the range.
    private string ProjectMarkedText(string text, int start, int length)
    {
        if (start < 0 || length <= 0 || start > text.Length - length) return text;
        _replacement = (start, length);
        return text[..start] + TextCasing.Convert(text.Substring(start, length), _casing) + text[(start + length)..];
    }

    // Anchor the suffix at the caret so inserting "a" before an existing "a" leaves the latter intact.
    private (int Start, string Value)? ConvertedEdit(Editor editor, ITextBox view, string text)
    {
        var old = view.Text ?? string.Empty;
        var selection = _replacement;
        _replacement = default;
        if (UndoHistory(editor) is { IsUndoing: true } or { IsRedoing: true }) return null;
        return TextCasing.ConvertedEdit(old, text, selection, ReadSelection(editor)?.Start ?? text.Length, _casing);
    }

    private static string LimitInsertion(string text, int room)
    {
        if (room >= text.Length) return text;
        if (room <= 0) return string.Empty;
        return text.Substring(0, char.IsHighSurrogate(text[room - 1]) ? room - 1 : room);
    }

    private void ReportSelection(Editor editor)
    {
        if (ReadSelection(editor) is not { } current || current == _reportedSelection) return;
        _reportedSelection = current;
        if (_casing != CharacterCasing.Normal && VirtualView is { IsPassword: false } view)
        {
#if IOS
            var native = editor.Text;
#else
            var native = editor.Value;
#endif
#if IOS
            bool composing = editor.MarkedTextRange is not null;
#else
            bool composing = editor.HasMarkedText;
#endif
            if (!composing && native == view.Text) _replacement = (current.Start, current.Length);
        }
        VirtualView?.OnSelectionChanged();
    }

    private static void MapTextBoxEdit(IViewHandler<ITextBox, PlatformView<Field>> handler, ITextBox view, object? args)
    {
        if (args is not TextBoxEditRequest request || handler is not TextBoxHandler owner ||
            handler.PlatformView?.View is not { } field) return;
#if IOS
        var editor = field;
#else
        // A window shares its field editor. Never edit another control or move focus on a query.
        if (field.CurrentEditor is not NSTextView editor) return;
#endif
        if (ReadSelection(editor) is not { } selection) return;
        var operation = request.Operation;
        if (operation == TextBoxEditOperation.GetSelection)
        {
            (request.Start, request.Length, request.CaretAtStart) = selection;
            request.Handled = true;
            return;
        }

        switch (operation)
        {
            case TextBoxEditOperation.Select:
                if (!Select(editor, request)) return;
                break;
            case TextBoxEditOperation.ReplaceSelection:
                if (view.IsReadOnly) return;
                var insertion = request.Text ?? string.Empty;
                if (view.MaxLength > 0)
                    insertion = LimitInsertion(insertion, view.MaxLength - (TextLength(editor) - selection.Length));
                if (insertion.Length != 0 || selection.Length != 0)
                    Replace(editor, insertion);
                break;
            case TextBoxEditOperation.Copy:
                if (view.IsPassword || selection.Length == 0) return;
                editor.Copy(field);
                request.Result = true;
                break;
            case TextBoxEditOperation.Cut:
                if (view.IsReadOnly || view.IsPassword || selection.Length == 0) return;
                editor.Cut(field);
                request.Result = true;
                break;
            case TextBoxEditOperation.Paste:
                if (view.IsReadOnly) return;
#if IOS
                editor.Paste(field);
                request.Result = true;
#else
                // Enforce the insertion budget before AppKit changes the buffer so
                // a long paste in the middle cannot truncate the trailing text.
                if (NSPasteboard.GeneralPasteboard.GetStringForType(NSPasteboardType.String.GetConstant()!) is { Length: > 0 } pasted)
                {
                    if (view.MaxLength > 0)
                        pasted = LimitInsertion(pasted, view.MaxLength - (TextLength(editor) - selection.Length));
                    if (pasted.Length != 0)
                    {
                        Replace(editor, pasted);
                        request.Result = true;
                    }
                }
#endif
                break;
            case TextBoxEditOperation.Undo:
            case TextBoxEditOperation.Redo:
            case TextBoxEditOperation.QueryUndo:
            case TextBoxEditOperation.QueryRedo:
                if (view.IsReadOnly || UndoHistory(editor) is not { } history) return;
                request.Result = operation is TextBoxEditOperation.Undo or TextBoxEditOperation.QueryUndo
                    ? history.CanUndo : history.CanRedo;
                if (request.Result && operation == TextBoxEditOperation.Undo) history.Undo();
                if (request.Result && operation == TextBoxEditOperation.Redo) history.Redo();
                break;
            default:
                return;
        }
        request.Handled = true;
        if (operation is TextBoxEditOperation.ReplaceSelection or TextBoxEditOperation.Undo or TextBoxEditOperation.Redo or TextBoxEditOperation.Cut or TextBoxEditOperation.Paste)
        {
#if IOS
            owner.Field_EditingChanged(field, EventArgs.Empty);
#else
            owner.OnFieldTextChanged(field);
#endif
        }
        owner.ReportSelection(editor);
    }

#if IOS
    private static int TextLength(UITextField editor) => editor.Text?.Length ?? 0;
    private static NSUndoManager? UndoHistory(UITextField field) => field.UndoManager;

    private void SelectionDidChange(object? sender, EventArgs args)
    {
        if (sender is UITextField field) ReportSelection(field);
    }

    private static (int Start, int Length, bool? AtStart)? ReadSelection(UITextField field)
    {
        if (field.SelectedTextRange is not { } range) return null;
        var start = (int)field.GetOffsetFromPosition(field.BeginningOfDocument, range.Start);
        var length = (int)field.GetOffsetFromPosition(range.Start, range.End);
        return (start, length, null);
    }

    private static bool Select(UITextField field, TextBoxEditRequest request)
    {
        if (field.GetPosition(field.BeginningOfDocument, request.Start) is not { } start ||
            field.GetPosition(start, request.Length) is not { } end ||
            field.GetTextRange(start, end) is not { } range) return false;
        field.SelectedTextRange = range;
        return true;
    }

    private static void Replace(UITextField field, string text)
    {
        // DeleteBackward can also remove an adjacent space (UIKit smart deletion).
        if (field.SelectedTextRange is { } range) field.ReplaceText(range, text);
    }
#else
    // AppKit normally implements these key equivalents through an Edit menu. A window
    // can have no such menu. Only run a command explicitly yielded by the active binding.
    internal bool PerformMenuCommand(KeyEventArgs key)
    {
        if (VirtualView is not { } view) return false;
        foreach (var (command, gesture) in TextEditingGestures.For())
        {
            if (!gesture.Matches(key)) continue;
            TextBoxEditRequest request;
            if (command == ApplicationCommands.Copy) request = new(TextBoxEditOperation.Copy);
            else if (command == ApplicationCommands.Cut) request = new(TextBoxEditOperation.Cut);
            else if (command == ApplicationCommands.Paste) request = new(TextBoxEditOperation.Paste);
            else if (command == ApplicationCommands.Undo) request = new(TextBoxEditOperation.Undo);
            else if (command == ApplicationCommands.Redo) request = new(TextBoxEditOperation.Redo);
            else if (command == ApplicationCommands.SelectAll) request = new(TextBoxEditOperation.Select, 0, view.Text?.Length ?? 0);
            else return false;
            MapTextBoxEdit(this, view, request);
            return request.Handled;
        }
        return false;
    }

    private static int TextLength(NSTextView editor) => editor.Value?.Length ?? 0;

    // NSResponder.undoManager is not projected by the .NET AppKit binding.
    private static NSUndoManager? UndoHistory(NSTextView editor)
    {
        using var key = new NSString("undoManager");
        return editor.ValueForKey(key) as NSUndoManager;
    }

    private sealed class EditingTextField(CoreGraphics.CGRect frame) : NSTextField(frame)
    {
        internal WeakReference<TextBoxHandler>? Owner;

        public override bool BecomeFirstResponder()
        {
            var accepted = base.BecomeFirstResponder();
            if (accepted && Owner?.TryGetTarget(out var owner) == true) owner.ObserveEditor(this);
            return accepted;
        }
    }

    private IDisposable? _selectionObserver;

    private void ObserveEditor(NSTextField field)
    {
        if (field.CurrentEditor is not NSTextView editor || _selectionObserver is not null) return;
        // AppKit's controlTextDidBeginEditing can arrive only after the first mutation.
        // The very first shortcut must already be routed to this field.
        VirtualView?.OnGotFocus(EventArgs.Empty);
        _selectionObserver = WeakViewNotification.Observe(NSTextView.DidChangeSelectionNotification,
            this, static (owner, notification) =>
            {
                if (notification.Object is NSTextView current &&
                    owner.PlatformView?.View?.CurrentEditor == current) owner.ReportSelection(current);
            }, editor);
        ReportSelection(editor);
    }

    private void StopObservingEditor()
    {
        _selectionObserver?.Dispose();
        _selectionObserver = null;
        _reportedSelection = default;
    }

    private static (int Start, int Length, bool? AtStart)? ReadSelection(NSTextView editor)
    {
        var range = editor.SelectedRange;
        return ((int)range.Location, (int)range.Length, range.Length != 0 && editor.SelectionAffinity() == NSSelectionAffinity.Upstream);
    }

    private static bool Select(NSTextView editor, TextBoxEditRequest request)
    {
        var range = new NSRange(request.Start, request.Length);
        editor.SetSelectedRange(range, request.CaretAtStart == true ? NSSelectionAffinity.Upstream : NSSelectionAffinity.Downstream, false);
        editor.ScrollRangeToVisible(range);
        return true;
    }

    private static void Replace(NSTextView editor, string text)
    {
        using var replacement = new NSString(text);
        editor.BreakUndoCoalescing();
        editor.InsertText(replacement, editor.SelectedRange);
        editor.BreakUndoCoalescing();
    }
#endif
}
