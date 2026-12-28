using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.Input;

/// <summary>
/// A pointer command binding (WPF <c>MouseBinding</c>): a click, double click or wheel gesture, with modifiers, runs a
/// command. Drags are stateful and belong to interactions, not bindings. Lives in the same <see cref="InputBindingCollection"/>
/// as key bindings and is offered before the element's own pointer handling.
/// </summary>
public sealed class PointerBinding : InputBinding
{
    public static readonly BindableProperty<PointerBinding, PointerGesture?> GestureProperty =
        BindableProperty<PointerBinding, PointerGesture?>.Create(nameof(Gesture), null,
            validateValue: static (_, value) => value is not { Action: PointerGestureAction.Drag });
    public PointerGesture? Gesture { get => GetValue(GestureProperty); set => SetValue(GestureProperty, value); }
    public override bool Matches(KeyEventArgs args) => false;
    public bool Matches(PointerGestureAction action, PointerEventArgs args)
        => Gesture is { } gesture && gesture.Action == action && gesture.Matches(args.Button, args.Modifiers, args.Device);

    internal bool TryInvoke(PointerGestureAction action, PointerEventArgs args, InputBindingCollection? owner, object? target)
    {
        if (args is null) throw new ArgumentNullException(nameof(args));
        if (args.Handled || !IsEnabled || !Matches(action, args) || Command is not { } command) return false;
        var parameter = CommandParameter;
        var targeted = target is not null ? command as IInputTargetCommand : null;
        if (!(targeted?.CanExecute(parameter, target, args) ?? command.CanExecute(parameter))) return false;
        if (args.Handled || !IsEnabled || !ReferenceEquals(Command, command) || owner?.IsCurrent(this) == false) return false;
        if (targeted is not null) { if (!targeted.Execute(parameter, target, args)) return false; args.Handled = true; return true; }
        args.Handled = true;
        command.Execute(parameter);
        return true;
    }
}
