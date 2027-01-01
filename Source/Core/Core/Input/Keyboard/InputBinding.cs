using MicroSugar.Mxui.Data;
using System.Windows.Input;

namespace MicroSugar.Mxui.Input;

internal interface IDrawingInputBindingOwner
{
    void BindInputBindingValue(InputBinding binding, BindableProperty property, IBindableValueFactory factory);
}

/// <summary>A nonvisual command declaration. Hosts choose routing scope; it never registers a global shortcut.</summary>
public abstract class InputBinding : BindableObject
{
    internal WeakReference<IDrawingInputBindingOwner>? DrawingOwner { get; set; }
    public static readonly BindableProperty<InputBinding, ICommand?> CommandProperty =
        BindableProperty<InputBinding, ICommand?>.Create(nameof(Command), null);
    public static readonly BindableProperty<InputBinding, object?> CommandParameterProperty =
        BindableProperty<InputBinding, object?>.Create(nameof(CommandParameter), null);
    public static readonly BindableProperty<InputBinding, bool> IsEnabledProperty =
        BindableProperty<InputBinding, bool>.Create(nameof(IsEnabled), true);
    public static readonly BindableProperty<InputBinding, bool> AllowRepeatProperty =
        BindableProperty<InputBinding, bool>.Create(nameof(AllowRepeat), false);
    public ICommand? Command { get => GetValue(CommandProperty); set => SetValue(CommandProperty, value); }
    public object? CommandParameter { get => GetValue(CommandParameterProperty); set => SetValue(CommandParameterProperty, value); }
    public bool IsEnabled { get => GetValue(IsEnabledProperty); set => SetValue(IsEnabledProperty, value); }
    public bool AllowRepeat { get => GetValue(AllowRepeatProperty); set => SetValue(AllowRepeatProperty, value); }
    /// <summary>True for a binding created from its owner's defaults (a control's own behaviour); false for one the
    /// application added. An element may yield its default bindings for a key (a text editor yielding a key its
    /// composite owner reserved); application bindings still run.</summary>
    public bool IsDefault { get; internal set; }
    public abstract bool Matches(KeyEventArgs args);
    /// <summary>Checks current command state on every key; disabled declarations leave input unhandled.</summary>
    public bool TryInvoke(KeyEventArgs args)
        => TryInvoke(args, null);

    // allowReserved: true for the editor's own bindings. A key reserved for text editing is only kept from the
    // bindings of the editor's ancestors, not from the editor itself.
    // target: the element that received the key, for IInputTargetCommand (routed) commands.
    internal bool TryInvoke(KeyEventArgs args, InputBindingCollection? owner, bool allowReserved = false, object? target = null)
    {
        if (args is null) throw new ArgumentNullException(nameof(args));
        if (args.Handled || args.IsComposing || args.IsTextInputReserved && !allowReserved || args.Key is Key.None or Key.ImeProcessed ||
            !IsEnabled || !Matches(args) || Command is not { } command) return false;
        var parameter = CommandParameter;
        var targeted = target is not null ? command as IInputTargetCommand : null;
        if (!(targeted?.CanExecute(parameter, target, args) ?? command.CanExecute(parameter))) return false;
        // CanExecute is application code: it may remove this declaration or dispose its scope.
        if (args.Handled || !IsEnabled || !ReferenceEquals(Command, command) || owner?.IsCurrent(this) == false) return false;
        // Consume a repeat without executing again, so a parent shortcut cannot accidentally run.
        if (args.IsRepeat && !AllowRepeat) { args.Handled = true; return true; }
        if (targeted is not null)
        {
            // A routed command reports whether a handler took it; an untaken key keeps routing.
            if (!targeted.Execute(parameter, target, args)) return false;
            // A native control may implement it by its platform's processing of this very key: stop routing, keep it unhandled.
            if (!args.IsLeftToPlatform) args.Handled = true;
            return true;
        }
        args.Handled = true;
        command.Execute(parameter);
        return true;
    }
}
