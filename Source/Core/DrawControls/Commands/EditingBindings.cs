using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

// Actions are independent of the physical key that invoked them. For example
// both Command+Left and Home can mean line start; remapping does not change that.
internal static class EditingBindings
{
    internal static readonly RoutedCommand LineBreak = new("InsertLineBreak", typeof(DrawingTextBox));
    internal static readonly RoutedCommand Tab = new("InsertTab", typeof(DrawingTextBox));
    internal readonly record struct Operation(Key Key, bool Extend = false, bool Shortcut = false, bool Word = false);
    private static readonly Dictionary<RoutedCommand, Operation> Operations = new()
    {
        [ApplicationCommands.SelectAll] = new(Key.A, Shortcut: true),
        [ApplicationCommands.Copy] = new(Key.C, Shortcut: true),
        [ApplicationCommands.Cut] = new(Key.X, Shortcut: true),
        [ApplicationCommands.Paste] = new(Key.V, Shortcut: true),
        [ApplicationCommands.Undo] = new(Key.Z, Shortcut: true),
        [ApplicationCommands.Redo] = new(Key.Y, Shortcut: true),
        [EditingCommands.MoveLeftByCharacter] = new(Key.Left),
        [EditingCommands.MoveRightByCharacter] = new(Key.Right),
        [EditingCommands.MoveLeftByWord] = new(Key.Left, Word: true),
        [EditingCommands.MoveRightByWord] = new(Key.Right, Word: true),
        [EditingCommands.MoveUpByLine] = new(Key.Up),
        [EditingCommands.MoveDownByLine] = new(Key.Down),
        [EditingCommands.MoveUpByPage] = new(Key.PageUp),
        [EditingCommands.MoveDownByPage] = new(Key.PageDown),
        [EditingCommands.MoveToLineStart] = new(Key.Home),
        [EditingCommands.MoveToLineEnd] = new(Key.End),
        [EditingCommands.MoveToDocumentStart] = new(Key.Home, Shortcut: true),
        [EditingCommands.MoveToDocumentEnd] = new(Key.End, Shortcut: true),
        [EditingCommands.SelectLeftByCharacter] = new(Key.Left, Extend: true),
        [EditingCommands.SelectRightByCharacter] = new(Key.Right, Extend: true),
        [EditingCommands.SelectLeftByWord] = new(Key.Left, Extend: true, Word: true),
        [EditingCommands.SelectRightByWord] = new(Key.Right, Extend: true, Word: true),
        [EditingCommands.SelectUpByLine] = new(Key.Up, Extend: true),
        [EditingCommands.SelectDownByLine] = new(Key.Down, Extend: true),
        [EditingCommands.SelectUpByPage] = new(Key.PageUp, Extend: true),
        [EditingCommands.SelectDownByPage] = new(Key.PageDown, Extend: true),
        [EditingCommands.SelectToLineStart] = new(Key.Home, Extend: true),
        [EditingCommands.SelectToLineEnd] = new(Key.End, Extend: true),
        [EditingCommands.SelectToDocumentStart] = new(Key.Home, Extend: true, Shortcut: true),
        [EditingCommands.SelectToDocumentEnd] = new(Key.End, Extend: true, Shortcut: true),
        [EditingCommands.Backspace] = new(Key.Back),
        [EditingCommands.Delete] = new(Key.Delete),
        [EditingCommands.DeletePreviousWord] = new(Key.Back, Word: true),
        [EditingCommands.DeleteNextWord] = new(Key.Delete, Word: true),
        [LineBreak] = new(Key.Return),
        [Tab] = new(Key.Tab),
    };

    internal static void Register<T>(bool editable, Action<T, KeyEventArgs, Operation> execute,
        Func<T, bool> enabled, Func<T, Operation, bool> available) where T : DrawingElement
    {
        bool Supports(Operation op) => editable || op.Key is not
            (Key.Tab or Key.Return or Key.Delete or Key.Back or Key.PageUp or Key.PageDown or Key.Z or Key.Y);
        InputDefaults.Register(typeof(T), Defaults);
        foreach (var pair in Operations)
        {
            if (!Supports(pair.Value)) continue;
            CommandManager.RegisterClassCommandBinding(typeof(T), new CommandBinding(pair.Key,
                (_, e) =>
                {
                    var input = e.Key ?? new KeyEventArgs(default);
                    execute((T)e.Source, input, pair.Value);
                    e.Handled = input.Handled;
                }, (_, e) => e.CanExecute = ReferenceEquals(e.Source, e.Target) &&
                    (e.Input is null && pair.Key.OwnerType == typeof(ApplicationCommands)
                        ? available((T)e.Source, pair.Value) : enabled((T)e.Source))));
        }
        IEnumerable<InputBinding> Defaults()
        {
            foreach (var binding in TextEditingGestures.CreateBindings())
                if (binding.Command is RoutedCommand command && Supports(Operations[command])) yield return binding;
            // Preserve the existing relaxed shortcuts, without overriding the
            // platform's word navigation, undo or line-boundary gestures.
            foreach (var pair in Operations)
            {
                var op = pair.Value;
                if (!Supports(op)) continue;
                if (op.Shortcut && op.Key is Key.A or Key.C or Key.V or Key.X or Key.Y)
                    yield return Bind(op.Key, GestureModifiers.Primary | GestureModifiers.Shift, pair.Key);
                if (op.Key == Key.Return)
                    for (var flags = GestureModifiers.None; flags <= (GestureModifiers.Primary | GestureModifiers.Alt | GestureModifiers.Shift); flags++)
                        if ((flags & ~(GestureModifiers.Primary | GestureModifiers.Alt | GestureModifiers.Shift)) == 0)
                            yield return Bind(op.Key, flags, pair.Key);
                if (op.Key == Key.Tab) yield return Bind(op.Key, GestureModifiers.None, pair.Key);
            }
        }
        static KeyBinding Bind(Key key, GestureModifiers flags, RoutedCommand command) =>
            new() { Command = command, Gesture = new KeyGesture(key, flags), AllowRepeat = true };
    }
}
