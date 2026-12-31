using System.Collections.ObjectModel;
using System.Windows.Input;

namespace MicroSugar.Mxui.Input;

/// <summary>
/// A user action of a control as a command (WPF <c>RoutedCommand</c>). Executing it with a target looks for a
/// handler from that target outward (<see cref="ICommandTarget.CommandParent"/>: the visual parent, and from a drawing
/// scene on to the native view hosting it, up to the window). On each target the application's
/// <see cref="ICommandTarget.CommandBindings"/> come first, then the class bindings the control registered
/// (<see cref="CommandManager.RegisterClassCommandBinding"/>), so an application can take over, extend or disable a
/// built-in action. Native views and drawn elements share commands, bindings and defaults. Default gestures reach
/// commands through <see cref="InputDefaults"/> and <see cref="KeyBinding"/>; without a target the command does nothing.
/// </summary>
public sealed class RoutedCommand : IInputTargetCommand
{
    public RoutedCommand(string name, Type ownerType)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A command name is required.", nameof(name));
        Name = name; OwnerType = ownerType ?? throw new ArgumentNullException(nameof(ownerType));
    }
    public string Name { get; }
    public Type OwnerType { get; }
    public event EventHandler? CanExecuteChanged;
    /// <summary>Tells command sources (buttons, menu items) to query <see cref="CanExecute(object?, object?)"/> again.</summary>
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    bool ICommand.CanExecute(object? parameter) => false;
    void ICommand.Execute(object? parameter) { }

    public bool CanExecute(object? parameter, object? target) => CanExecute(parameter, target, null);
    public void Execute(object? parameter, object? target) => Execute(parameter, target, null);
    /// <summary>With the input that triggered it (a <see cref="KeyEventArgs"/> or <see cref="PointerEventArgs"/> from a binding).</summary>
    public bool CanExecute(object? parameter, object? target, object? input)
        => target is ICommandTarget element && CommandManager.Route(this, parameter, element, execute: false, input);
    /// <summary>Runs the command; true when a binding handled it (a key stays unhandled otherwise).</summary>
    public bool Execute(object? parameter, object? target, object? input)
        => target is ICommandTarget element && CommandManager.Route(this, parameter, element, execute: true, input);
    /// <summary>Executes against <paramref name="target"/>; true when a binding handled it.</summary>
    public bool TryExecute(object? parameter, object? target) => Execute(parameter, target, null);
    public override string ToString() => OwnerType.Name + "." + Name;
}

public sealed class CanExecuteRoutedEventArgs : EventArgs
{
    internal CanExecuteRoutedEventArgs(RoutedCommand command, object? parameter, ICommandTarget source, ICommandTarget target, object? input)
    { Command = command; Parameter = parameter; Source = source; Target = target; Input = input; }
    /// <summary>The input that triggered the command, when a binding ran it: the key (real modifiers, repeat) or pointer.</summary>
    public object? Input { get; }
    public KeyEventArgs? Key => Input as KeyEventArgs;
    public PointerEventArgs? Pointer => Input as PointerEventArgs;
    public RoutedCommand Command { get; }
    public object? Parameter { get; }
    /// <summary>The element whose binding is being asked.</summary>
    public ICommandTarget Source { get; }
    /// <summary>The element the command was executed against (the focused element for a key).</summary>
    public ICommandTarget Target { get; }
    /// <summary>Defaults to true. Set false to disable the command here; set <see cref="ContinueRouting"/> to let an
    /// outer or class binding decide instead.</summary>
    public bool CanExecute { get; set; } = true;
    public bool ContinueRouting { get; set; }
}

public sealed class ExecutedRoutedEventArgs : EventArgs
{
    internal ExecutedRoutedEventArgs(RoutedCommand command, object? parameter, ICommandTarget source, ICommandTarget target, object? input)
    { Command = command; Parameter = parameter; Source = source; Target = target; Input = input; }
    /// <summary>The input that triggered the command, when a binding ran it: the key (real modifiers, repeat) or pointer.</summary>
    public object? Input { get; }
    public KeyEventArgs? Key => Input as KeyEventArgs;
    public PointerEventArgs? Pointer => Input as PointerEventArgs;
    public RoutedCommand Command { get; }
    public object? Parameter { get; }
    public ICommandTarget Source { get; }
    public ICommandTarget Target { get; }
    /// <summary>Defaults to true. Set false when the action did not happen (the key then keeps routing), or to let the
    /// next binding (for example the control's own) run as well.</summary>
    public bool Handled { get; set; } = true;
}

/// <summary>Connects a <see cref="RoutedCommand"/> to handlers on a view, an element or a control class.</summary>
public sealed class CommandBinding
{
    public CommandBinding(RoutedCommand command) => Command = command ?? throw new ArgumentNullException(nameof(command));
    public CommandBinding(RoutedCommand command, EventHandler<ExecutedRoutedEventArgs> executed,
        EventHandler<CanExecuteRoutedEventArgs>? canExecute = null) : this(command)
    { Executed += executed ?? throw new ArgumentNullException(nameof(executed)); if (canExecute is not null) CanExecute += canExecute; }
    public RoutedCommand Command { get; }
    public event EventHandler<ExecutedRoutedEventArgs>? Executed;
    public event EventHandler<CanExecuteRoutedEventArgs>? CanExecute;
    internal bool HasExecuted => Executed is not null;
    internal void OnCanExecute(ICommandTarget sender, CanExecuteRoutedEventArgs args) => CanExecute?.Invoke(sender, args);
    internal void OnExecuted(ICommandTarget sender, ExecutedRoutedEventArgs args) => Executed?.Invoke(sender, args);
}

public sealed class CommandBindingCollection : Collection<CommandBinding>
{
    protected override void InsertItem(int index, CommandBinding item) => base.InsertItem(index, item ?? throw new ArgumentNullException(nameof(item)));
    protected override void SetItem(int index, CommandBinding item) => base.SetItem(index, item ?? throw new ArgumentNullException(nameof(item)));
}

/// <summary>Class command bindings and command routing.</summary>
public static class CommandManager
{
    private static readonly List<(Type Type, CommandBinding Binding, long Order)> ClassBindings = new();
    private static long _order;

    /// <summary>Registers a control's own implementation of a command for every instance of <paramref name="controlType"/>
    /// (and derived types). Application bindings on an element run before it.</summary>
    public static IDisposable RegisterClassCommandBinding(Type controlType, CommandBinding binding)
    {
        if (controlType is null) throw new ArgumentNullException(nameof(controlType));
        if (binding is null) throw new ArgumentNullException(nameof(binding));
        if (!typeof(ICommandTarget).IsAssignableFrom(controlType)) throw new ArgumentException("Class bindings belong to command target types (views and drawing elements).", nameof(controlType));
        var entry = (controlType, binding, ++_order);
        lock (ClassBindings) ClassBindings.Add(entry);
        return new Registration(entry);
    }

    private sealed class Registration((Type, CommandBinding, long) entry) : IDisposable
    {
        private bool _disposed;
        public void Dispose() { if (_disposed) return; _disposed = true; lock (ClassBindings) ClassBindings.Remove(entry); }
    }

    internal static bool Route(RoutedCommand command, object? parameter, ICommandTarget target, bool execute, object? input = null)
        => Route(command, parameter, target, execute, input, out _);

    internal static bool Route(RoutedCommand command, object? parameter, ICommandTarget target, bool execute, object? input, out bool handled)
    {
        handled = false;
        var depth = 0;
        for (var element = target; element is not null && ++depth <= 4096; element = element.CommandParent)
        {
            if (element.IsDisposed) return false;
            foreach (var binding in Bindings(element, command))
            {
                var query = new CanExecuteRoutedEventArgs(command, parameter, element, target, input);
                binding.OnCanExecute(element, query);
                if (query.ContinueRouting) continue;
                if (!query.CanExecute) { handled = true; return false; }
                if (!binding.HasExecuted) continue;
                handled = true;
                if (!execute) return true;
                var run = new ExecutedRoutedEventArgs(command, parameter, element, target, input);
                binding.OnExecuted(element, run);
                if (run.Handled) return true;
            }
        }
        return false;
    }

    private static IEnumerable<CommandBinding> Bindings(ICommandTarget element, RoutedCommand command)
    {
        var own = element is ICommandBindingSource lazy ? lazy.CommandBindingsIfCreated : element.CommandBindings;
        if (own is { Count: > 0 })
            foreach (var binding in own.ToArray()) if (ReferenceEquals(binding.Command, command)) yield return binding;
        (Type Type, CommandBinding Binding, long Order)[] snapshot;
        lock (ClassBindings) snapshot = ClassBindings.Where(entry => ReferenceEquals(entry.Binding.Command, command) && entry.Type.IsInstanceOfType(element)).ToArray();
        foreach (var entry in snapshot.OrderBy(entry => Distance(element.GetType(), entry.Type)).ThenBy(entry => entry.Order)) yield return entry.Binding;
    }

    private static int Distance(Type actual, Type declared)
    {
        var distance = 0;
        for (var current = actual; current is not null; current = current.BaseType, distance++) if (current == declared) return distance;
        return int.MaxValue;
    }
}
