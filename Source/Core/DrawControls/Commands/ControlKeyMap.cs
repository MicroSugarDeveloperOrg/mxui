using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

// Keep the physical key on the routed event. The control's operation takes the
// direction of its declared action, even when the gesture has been remapped.
internal static class ControlKeyMap
{
    internal static bool Matches(DrawingElement owner, KeyEventArgs input, RoutedCommand action)
    {
        var bindings = owner.InputBindings;
        for (var i = 0; i < bindings.Count; i++)
            if (bindings[i] is { IsEnabled: true } binding && binding.Command == action && binding.Matches(input)) return true;
        return false;
    }

    // A retained popup has a separate visual route. Offer only the owner's relevant
    // action, preserving the actual key, reservation, CanExecute and binding lifetime checks.
    internal static bool Forward(DrawingElement owner, KeyEventArgs input, RoutedCommand action,
        Func<InputBinding, bool>? eligible = null)
    {
        var bindings = owner.InputBindings;
        for (var i = 0; i < bindings.Count; i++)
        {
            var binding = bindings[i];
            if (binding.Command == action && binding.IsEnabled && binding.Matches(input) &&
                (eligible is null || eligible(binding)) && bindings.IsCurrent(binding))
                return binding.TryInvoke(input, bindings, true, owner);
        }
        return false;
    }

    internal static void Register<T>(Action<T, KeyEventArgs, IDrawingElement, Key> execute,
        GestureModifiers allowed, params (Key Key, RoutedCommand Action)[] map) where T : DrawingElement
        => RegisterWithBindings(execute, allowed, null, map);

    internal static void RegisterWithBindings<T>(Action<T, KeyEventArgs, IDrawingElement, Key> execute,
        GestureModifiers allowed, Func<IEnumerable<InputBinding>>? additional,
        params (Key Key, RoutedCommand Action)[] map) where T : DrawingElement
    {
        InputDefaults.Register(typeof(T), Defaults);
        IEnumerable<InputBinding> Defaults()
        {
            if (additional != null)
                foreach (var binding in additional())
                    yield return binding;
            foreach (var (key, command) in map)
                for (var flags = GestureModifiers.None; flags <= allowed; flags++)
                    if ((flags & ~allowed) == 0)
                        yield return new KeyBinding { Gesture = new KeyGesture(key, flags), Command = command, AllowRepeat = true };
        }
        foreach (var (key, command) in map)
        {
            CommandManager.RegisterClassCommandBinding(typeof(T), new CommandBinding(command, (_, e) =>
            {
                if (e.Target is not IDrawingElement target) { e.Handled = false; return; }
                var input = e.Key ?? new KeyEventArgs(default);
                execute((T)e.Source, input, target, key);
                e.Handled = input.Handled;
            }));
        }
    }
}
