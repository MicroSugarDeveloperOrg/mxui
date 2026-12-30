using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

// the native text box's editing keys are bindings to the shared ApplicationCommands/EditingCommands, built from the
// platform's gesture table. A platform gesture is implemented by the native control itself (the key is left to it); a
// gesture the application binds instead runs the command through the text box's editing operations. A platform editing key
// no binding takes any more is swallowed, so removing or rebinding a default really changes what the key does.
public partial class TextBox
{
    static TextBox()
    {
        InputDefaults.Register(typeof(TextBox), TextEditingGestures.CreateBindings);
        foreach (var command in TextEditingGestures.Commands)
            CommandManager.RegisterClassCommandBinding(typeof(TextBox), new CommandBinding(command, OnEditingExecuted, OnEditingCanExecute));
    }

    private static readonly HashSet<RoutedCommand> ModifyingCommands = new()
    {
        ApplicationCommands.Cut, ApplicationCommands.Paste, ApplicationCommands.Undo, ApplicationCommands.Redo,
        EditingCommands.Backspace, EditingCommands.Delete, EditingCommands.DeletePreviousWord, EditingCommands.DeleteNextWord,
    };

    // AppKit can scroll on Home/End without moving the caret. Execute these aliases
    // through the selection API, leaving the native Command/Option arrows untouched.
    private static bool LeaveEditingToPlatform(RoutedCommand command, KeyEventArgs key)
        => !(KeyboardConventions.Current == KeyboardConvention.Apple && key.Key is Key.Home or Key.End)
            && TextEditingGestures.IsPlatformGesture(command, key);

    private static void OnEditingCanExecute(object? sender, CanExecuteRoutedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, e.Target) || e.Source is not TextBox box) { e.ContinueRouting = true; return; }
        if (e.Key is { } key && LeaveEditingToPlatform(e.Command, key)) return;
        e.CanExecute = !box.IsDisposed && !(box.IsReadOnly && ModifyingCommands.Contains(e.Command)) && box.CanPerformEditing(e.Command);
    }

    private static void OnEditingExecuted(object? sender, ExecutedRoutedEventArgs e)
    {
        var box = (TextBox)e.Source;
        if (e.Key is { } key && LeaveEditingToPlatform(e.Command, key)) { key.LeaveToPlatform(); return; }
        e.Handled = box.PerformEditing(e.Command);
    }

    // A software composition (candidate cursor) takes its keys before the editing defaults.
    protected override bool YieldsDefaultKey(KeyEventArgs e) => TextCompositionKeys.IsActive(this);

    // A gesture other than the platform's own: the command runs through the text box's editing members (TextBox.Editing).
    // Caret movement is computed here so every platform moves the same way; the text box is a single line, so line and
    // page movement go to the document edges.
    private bool CanPerformEditing(RoutedCommand command)
    {
        if (ReferenceEquals(command, ApplicationCommands.Copy)) return IsEditingSupported && !IsPassword && ReadSelection().Length > 0;
        if (ReferenceEquals(command, ApplicationCommands.Cut)) return IsEditingSupported && !IsPassword && ReadSelection().Length > 0;
        if (ReferenceEquals(command, ApplicationCommands.Paste)) return IsEditingSupported;
        if (ReferenceEquals(command, ApplicationCommands.Undo)) return CanUndo;
        if (ReferenceEquals(command, ApplicationCommands.Redo)) return CanRedo;
        return IsEditingSupported;
    }

    private bool PerformEditing(RoutedCommand command)
    {
        if (ReferenceEquals(command, ApplicationCommands.Copy)) return Copy();
        if (ReferenceEquals(command, ApplicationCommands.Cut)) return Cut();
        if (ReferenceEquals(command, ApplicationCommands.Paste)) return Paste();
        if (ReferenceEquals(command, ApplicationCommands.Undo)) return Undo();
        if (ReferenceEquals(command, ApplicationCommands.Redo)) return Redo();
        if (ReferenceEquals(command, ApplicationCommands.SelectAll)) { SelectAll(); return true; }
        var text = Text ?? string.Empty; var (start, length, atStart) = ReadSelection();
        var caret = atStart ? start : start + length; var anchor = atStart ? start + length : start;
        var convention = KeyboardConventions.Current;
        int Word(bool forward, int from) => IsPassword ? (forward ? text.Length : 0)
            : forward ? TextNavigation.NextWord(text, from, convention) : TextNavigation.PreviousWord(text, from);
        int? target = command switch
        {
            _ when ReferenceEquals(command, EditingCommands.MoveLeftByCharacter) || ReferenceEquals(command, EditingCommands.SelectLeftByCharacter) => TextNavigation.PreviousCharacter(text, caret),
            _ when ReferenceEquals(command, EditingCommands.MoveRightByCharacter) || ReferenceEquals(command, EditingCommands.SelectRightByCharacter) => TextNavigation.NextCharacter(text, caret),
            _ when ReferenceEquals(command, EditingCommands.MoveLeftByWord) || ReferenceEquals(command, EditingCommands.SelectLeftByWord) => Word(false, caret),
            _ when ReferenceEquals(command, EditingCommands.MoveRightByWord) || ReferenceEquals(command, EditingCommands.SelectRightByWord) => Word(true, caret),
            _ when IsAny(command, EditingCommands.MoveToLineStart, EditingCommands.SelectToLineStart, EditingCommands.MoveToDocumentStart, EditingCommands.SelectToDocumentStart,
                EditingCommands.MoveUpByLine, EditingCommands.SelectUpByLine, EditingCommands.MoveUpByPage, EditingCommands.SelectUpByPage) => 0,
            _ when IsAny(command, EditingCommands.MoveToLineEnd, EditingCommands.SelectToLineEnd, EditingCommands.MoveToDocumentEnd, EditingCommands.SelectToDocumentEnd,
                EditingCommands.MoveDownByLine, EditingCommands.SelectDownByLine, EditingCommands.MoveDownByPage, EditingCommands.SelectDownByPage) => text.Length,
            _ => null,
        };
        if (target is { } to)
        {
            if (SelectingCommands.Contains(command)) { SelectRange(Math.Min(anchor, to), Math.Abs(to - anchor), caretAtStart: to < anchor); return true; }
            // A plain character move first collapses a selection to its side.
            if (length != 0 && (ReferenceEquals(command, EditingCommands.MoveLeftByCharacter) || ReferenceEquals(command, EditingCommands.MoveRightByCharacter)))
                to = ReferenceEquals(command, EditingCommands.MoveLeftByCharacter) ? start : start + length;
            SelectRange(to, 0, false); return true;
        }
        if (IsReadOnly) return false;
        if (length == 0)
        {
            var (from, until) = command switch
            {
                _ when ReferenceEquals(command, EditingCommands.Backspace) => (TextNavigation.PreviousCharacter(text, caret), caret),
                _ when ReferenceEquals(command, EditingCommands.Delete) => (caret, TextNavigation.NextCharacter(text, caret)),
                _ when ReferenceEquals(command, EditingCommands.DeletePreviousWord) => (Word(false, caret), caret),
                _ when ReferenceEquals(command, EditingCommands.DeleteNextWord) => (caret, Word(true, caret)),
                _ => (-1, -1),
            };
            if (from < 0) return false;
            if (from == until) return true;
            SelectRange(from, until - from, false);
        }
        else if (!IsAny(command, EditingCommands.Backspace, EditingCommands.Delete, EditingCommands.DeletePreviousWord, EditingCommands.DeleteNextWord)) return false;
        return ReplaceSelection(string.Empty);
    }

    private static readonly HashSet<RoutedCommand> SelectingCommands = new()
    {
        EditingCommands.SelectLeftByCharacter, EditingCommands.SelectRightByCharacter, EditingCommands.SelectLeftByWord, EditingCommands.SelectRightByWord,
        EditingCommands.SelectUpByLine, EditingCommands.SelectDownByLine, EditingCommands.SelectUpByPage, EditingCommands.SelectDownByPage,
        EditingCommands.SelectToLineStart, EditingCommands.SelectToLineEnd, EditingCommands.SelectToDocumentStart, EditingCommands.SelectToDocumentEnd,
    };
    private static bool IsAny(RoutedCommand command, params RoutedCommand[] candidates)
    { foreach (var candidate in candidates) if (ReferenceEquals(command, candidate)) return true; return false; }

    // After the bindings and KeyDown handlers: a platform editing key that no current binding took would still be acted on
    // by the native control; swallow it so a removed or rebound default stays removed.
    private bool IsUnboundPlatformEditingKey(KeyEventArgs e)
        => ReferenceEquals(e.InputPreprocessedBy, this) && !e.Handled && !e.IsComposing && !e.IsLeftToPlatform && TextEditingGestures.IsAnyPlatformGesture(e);
}
