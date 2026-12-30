namespace MicroSugar.Mxui.Input;

/// <summary>
/// The platform's text editing gestures: which keys copy, paste, move the caret by word or to the line edge, and
/// so on, under <see cref="KeyboardConventions.Current"/>. Native and drawn text editors build their default bindings from
/// this table. A native editor implements a command by its platform's own processing when the key is the platform's
/// gesture for that command (<see cref="IsPlatformGesture"/>); any other gesture an application binds runs the command
/// through the editor's own editing operations.
/// </summary>
public static class TextEditingGestures
{
    private const GestureModifiers None = GestureModifiers.None, Shift = GestureModifiers.Shift, Alt = GestureModifiers.Alt,
        Primary = GestureModifiers.Primary, Ctrl = GestureModifiers.Ctrl, Cmd = GestureModifiers.Cmd;

    /// <summary>Every command the table can bind.</summary>
    public static IReadOnlyList<RoutedCommand> Commands { get; } = new[]
    {
        ApplicationCommands.SelectAll, ApplicationCommands.Copy, ApplicationCommands.Cut, ApplicationCommands.Paste, ApplicationCommands.Undo, ApplicationCommands.Redo,
        EditingCommands.Backspace, EditingCommands.Delete, EditingCommands.DeletePreviousWord, EditingCommands.DeleteNextWord,
        EditingCommands.MoveLeftByCharacter, EditingCommands.MoveRightByCharacter, EditingCommands.MoveLeftByWord, EditingCommands.MoveRightByWord,
        EditingCommands.MoveUpByLine, EditingCommands.MoveDownByLine, EditingCommands.MoveUpByPage, EditingCommands.MoveDownByPage,
        EditingCommands.MoveToLineStart, EditingCommands.MoveToLineEnd, EditingCommands.MoveToDocumentStart, EditingCommands.MoveToDocumentEnd,
        EditingCommands.SelectLeftByCharacter, EditingCommands.SelectRightByCharacter, EditingCommands.SelectLeftByWord, EditingCommands.SelectRightByWord,
        EditingCommands.SelectUpByLine, EditingCommands.SelectDownByLine, EditingCommands.SelectUpByPage, EditingCommands.SelectDownByPage,
        EditingCommands.SelectToLineStart, EditingCommands.SelectToLineEnd, EditingCommands.SelectToDocumentStart, EditingCommands.SelectToDocumentEnd,
    };

    private static readonly object Gate = new();
    private static (KeyboardConvention Convention, (RoutedCommand Command, KeyGesture Gesture)[] Table)? _cache;

    /// <summary>The gestures of <paramref name="convention"/> (or the current convention), in a stable order.</summary>
    public static IReadOnlyList<(RoutedCommand Command, KeyGesture Gesture)> For(KeyboardConvention? convention = null)
    {
        var wanted = convention ?? KeyboardConventions.Current;
        lock (Gate)
        {
            if (_cache is { } cached && cached.Convention == wanted) return cached.Table;
            var table = Build(wanted);
            if (convention is null || wanted == KeyboardConventions.Current) _cache = (wanted, table);
            return table;
        }
    }

    /// <summary>New default key bindings for the current convention (repeats allowed, as the platform does).</summary>
    public static IEnumerable<InputBinding> CreateBindings()
    {
        foreach (var (command, gesture) in For())
            yield return new KeyBinding { Command = command, Gesture = gesture, AllowRepeat = true };
    }

    /// <summary>True when <paramref name="key"/> is the current platform's own gesture for <paramref name="command"/>.</summary>
    public static bool IsPlatformGesture(RoutedCommand command, KeyEventArgs key)
    {
        foreach (var (candidate, gesture) in For())
            if (ReferenceEquals(candidate, command) && gesture.Matches(key)) return true;
        return false;
    }

    /// <summary>True when <paramref name="key"/> is any of the current platform's text editing gestures.</summary>
    public static bool IsAnyPlatformGesture(KeyEventArgs key)
    {
        foreach (var (_, gesture) in For())
            if (gesture.Matches(key)) return true;
        return false;
    }

    private static (RoutedCommand, KeyGesture)[] Build(KeyboardConvention convention)
    {
        var list = new List<(RoutedCommand, KeyGesture)>();
        void Add(RoutedCommand command, Key key, GestureModifiers modifiers = None) => list.Add((command, new KeyGesture(key, modifiers)));
        void Move(RoutedCommand move, RoutedCommand select, Key key, GestureModifiers modifiers = None)
        { Add(move, key, modifiers); Add(select, key, modifiers | Shift); }

        Add(ApplicationCommands.SelectAll, Key.A, Primary);
        Add(ApplicationCommands.Copy, Key.C, Primary);
        Add(ApplicationCommands.Cut, Key.X, Primary);
        Add(ApplicationCommands.Paste, Key.V, Primary);
        Add(ApplicationCommands.Undo, Key.Z, Primary);
        Add(ApplicationCommands.Redo, Key.Z, Primary | Shift);
        Move(EditingCommands.MoveLeftByCharacter, EditingCommands.SelectLeftByCharacter, Key.Left);
        Move(EditingCommands.MoveRightByCharacter, EditingCommands.SelectRightByCharacter, Key.Right);
        Move(EditingCommands.MoveUpByLine, EditingCommands.SelectUpByLine, Key.Up);
        Move(EditingCommands.MoveDownByLine, EditingCommands.SelectDownByLine, Key.Down);
        Move(EditingCommands.MoveUpByPage, EditingCommands.SelectUpByPage, Key.PageUp);
        Move(EditingCommands.MoveDownByPage, EditingCommands.SelectDownByPage, Key.PageDown);
        Add(EditingCommands.Backspace, Key.Backspace); Add(EditingCommands.Backspace, Key.Backspace, Shift);
        Add(EditingCommands.Delete, Key.Delete);
        if (convention == KeyboardConvention.Apple)
        {
            Move(EditingCommands.MoveLeftByWord, EditingCommands.SelectLeftByWord, Key.Left, Alt);
            Move(EditingCommands.MoveRightByWord, EditingCommands.SelectRightByWord, Key.Right, Alt);
            Move(EditingCommands.MoveToLineStart, EditingCommands.SelectToLineStart, Key.Left, Cmd);
            Move(EditingCommands.MoveToLineEnd, EditingCommands.SelectToLineEnd, Key.Right, Cmd);
            Move(EditingCommands.MoveToDocumentStart, EditingCommands.SelectToDocumentStart, Key.Up, Cmd);
            Move(EditingCommands.MoveToDocumentEnd, EditingCommands.SelectToDocumentEnd, Key.Down, Cmd);
            Move(EditingCommands.MoveToLineStart, EditingCommands.SelectToLineStart, Key.Home);
            Move(EditingCommands.MoveToLineEnd, EditingCommands.SelectToLineEnd, Key.End);
            Move(EditingCommands.MoveToDocumentStart, EditingCommands.SelectToDocumentStart, Key.Home, Cmd);
            Move(EditingCommands.MoveToDocumentEnd, EditingCommands.SelectToDocumentEnd, Key.End, Cmd);
            Add(EditingCommands.DeletePreviousWord, Key.Backspace, Alt);
            Add(EditingCommands.DeleteNextWord, Key.Delete, Alt);
        }
        else
        {
            Add(ApplicationCommands.Redo, Key.Y, Primary);
            Add(ApplicationCommands.Copy, Key.Insert, Primary);
            Add(ApplicationCommands.Paste, Key.Insert, Shift);
            Add(ApplicationCommands.Cut, Key.Delete, Shift);
            Move(EditingCommands.MoveLeftByWord, EditingCommands.SelectLeftByWord, Key.Left, Ctrl);
            Move(EditingCommands.MoveRightByWord, EditingCommands.SelectRightByWord, Key.Right, Ctrl);
            Move(EditingCommands.MoveToLineStart, EditingCommands.SelectToLineStart, Key.Home);
            Move(EditingCommands.MoveToLineEnd, EditingCommands.SelectToLineEnd, Key.End);
            Move(EditingCommands.MoveToDocumentStart, EditingCommands.SelectToDocumentStart, Key.Home, Ctrl);
            Move(EditingCommands.MoveToDocumentEnd, EditingCommands.SelectToDocumentEnd, Key.End, Ctrl);
            Add(EditingCommands.DeletePreviousWord, Key.Backspace, Ctrl);
            Add(EditingCommands.DeleteNextWord, Key.Delete, Ctrl);
        }
        return list.ToArray();
    }
}

