using MicroSugar.Mxui.Input;
using System.ComponentModel;
using System.Windows.Input;

namespace MicroSugar.Mxui.RenderSample.ViewModels;

public sealed class CursorViewModel : INotifyPropertyChanged
{
    private bool _isBusy = true, _isEnabled = true;
    private int _clicks;
    private string _status = "将鼠标移到控件上，观察系统指针形状。";
    public bool IsBusy { get => _isBusy; set { if (_isBusy == value) return; _isBusy = value; Changed(nameof(IsBusy)); } }
    public bool IsEnabled { get => _isEnabled; set { if (_isEnabled == value) return; _isEnabled = value; Changed(nameof(IsEnabled)); } }
    public string Status => _status;
    public ICommand ClickCommand { get; }
    public CursorViewModel() => ClickCommand = new Command(() => Report($"有效点击：{++_clicks}"));
    public void Report(string status) { _status = status; Changed(nameof(Status)); }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed(string name) => PropertyChanged?.Invoke(this, new(name));
}
