using System;
using System.Windows.Input;

namespace MicroSugar.Mxui.Input;

/// <summary>
/// 无参命令，实现 <see cref="ICommand"/>。等价于 WPF/UWP 的 RelayCommand。
/// 通过 <see cref="RaiseCanExecuteChanged"/> 通知可执行状态变化。
/// </summary>
public class Command : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public event EventHandler? CanExecuteChanged;

    public Command(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;

    public void Execute(object? parameter) => _execute();

    public void RaiseCanExecuteChanged()
        => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}