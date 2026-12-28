using System.Windows.Input;

namespace MicroSugar.Mxui.Input;

/// <summary>
/// A command that runs against an input target (for drawing views, a routed command that looks for a handler from the
/// focused element up). An <see cref="InputBinding"/> passes the element that received the input and the input itself
/// (<see cref="KeyEventArgs"/> or <see cref="PointerEventArgs"/>), so handlers see the real modifiers and repeat state,
/// and the key stays unhandled when no handler took it.
/// </summary>
public interface IInputTargetCommand : ICommand
{
    bool CanExecute(object? parameter, object? target, object? input);
    /// <summary>Runs the command; true when a handler took it.</summary>
    bool Execute(object? parameter, object? target, object? input);
}
