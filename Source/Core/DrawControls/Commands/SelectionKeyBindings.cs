using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

// Declarations for selectors. The logical key keeps existing virtual navigation hooks working
// when a command is remapped. Requests see the input's physical modifiers, not a guessed Ctrl.
internal static class SelectionKeyBindings
{
    // Keep the public virtual hooks and custom selection interactions on the actual
    // input. Only the built-in operations consult the synchronous command direction.
    [ThreadStatic] private static (KeyEventArgs? Input, Key Direction) _action;
    internal static Key ActionKey(KeyEventArgs input) =>
        ReferenceEquals(input, _action.Input) ? _action.Direction : input.Key;

    internal const GestureModifiers Standard = GestureModifiers.Primary | GestureModifiers.Shift;
    internal const GestureModifiers Any = Standard | GestureModifiers.Alt;
    internal readonly record struct Entry(Key Key, RoutedCommand Command,
        GestureModifiers Optional = Standard, GestureModifiers Required = GestureModifiers.None);

    internal static void Register<T>(Entry[] entries, Action<T, KeyEventArgs, IDrawingElement> run,
        Func<T, IDrawingElement, Key, KeyEventArgs?, bool> applies) where T : DrawingElement
    {
        foreach (var entry in entries)
            CommandManager.RegisterClassCommandBinding(typeof(T), new CommandBinding(entry.Command,
                (_, e) =>
                {
                    if (e.Target is not IDrawingElement target) return;
                    var input = e.Key ?? new KeyEventArgs(default);
                    var previous = _action;
                    try
                    {
                        _action = (input, entry.Key);
                        run((T)e.Source, input, target);
                        e.Handled = input.Handled;
                    }
                    finally { _action = previous; }
                },
                (_, e) => e.CanExecute = e.Source is T { IsInputEnabled: true } owner && e.Target is IDrawingElement target && applies(owner, target, entry.Key, e.Key)));
        InputDefaults.Register(typeof(T), Bindings);

        IEnumerable<InputBinding> Bindings()
        {
            foreach (var entry in entries)
            {
                var allowed = entry.Optional & ~entry.Required;
                for (var extra = GestureModifiers.None; extra <= Any; extra++)
                    if ((extra & ~allowed) == 0)
                        yield return new KeyBinding { Gesture = new KeyGesture(entry.Key, entry.Required | extra),
                            Command = entry.Command, AllowRepeat = true };
            }
        }
    }
}
