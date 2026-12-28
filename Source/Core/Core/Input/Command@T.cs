using System;
using System.Windows.Input;

namespace MicroSugar.Mxui.Input;

/// <summary>
/// 带参命令，实现 <see cref="ICommand"/>。参数类型 <typeparamref name="T"/>。
/// </summary>
public class Command<T> : ICommand
{
    private readonly Action<T> _execute;
    private readonly Func<T, bool>? _canExecute;

    public event EventHandler? CanExecuteChanged;

    public Command(Action<T> execute, Func<T, bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter)
        => _canExecute?.Invoke((T)parameter!) ?? true;

    public void Execute(object? parameter)
        => _execute((T)parameter!);

    public void RaiseCanExecuteChanged()
        => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}