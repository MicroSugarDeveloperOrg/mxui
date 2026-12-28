using System.ComponentModel;
using System.Windows.Input;
namespace MxuiSingleProject.ViewModels;
public sealed class MainViewModel : INotifyPropertyChanged
{
    private int _count;
    public string Platform => PlatformName.Value;
    public string CountText => $"Shared ViewModel count: {_count}";
    public ICommand IncrementCommand { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public MainViewModel() => IncrementCommand = new Increment(this);
    private sealed class Increment(MainViewModel owner) : ICommand
    {
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) { owner._count++; owner.PropertyChanged?.Invoke(owner, new(nameof(CountText))); }
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}
