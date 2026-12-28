using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleSwitchModel : INotifyPropertyChanged
{
    private bool? _checked = true, _busyChecked = false;
    private bool _enabled = true, _loading = true, _allowed = true;
    private int _activations;
    public bool? Checked { get => _checked; set { if (_checked == value) return; _checked = value; Changed(nameof(Checked)); } }
    public bool? BusyChecked { get => _busyChecked; set { if (_busyChecked == value) return; _busyChecked = value; Changed(nameof(BusyChecked)); } }
    public bool Enabled => _enabled;
    public bool Loading => _loading;
    public string Status => $"VM.Checked={Checked} · Busy={BusyChecked} · Loading={Loading} · Enabled={Enabled} · CanExecute={_allowed} · Calls={_activations}";
    public Command Activate { get; }
    public Command ToggleValue { get; }
    public Command ToggleBusyValue { get; }
    public Command ToggleLoading { get; }
    public Command ToggleEnabled { get; }
    public Command ToggleCommand { get; }
    public RenderSampleSwitchModel()
    {
        Activate = new(() => { _activations++; Changed(nameof(Status)); }, () => _allowed);
        ToggleValue = new(() => Checked = Checked != true);
        ToggleBusyValue = new(() => BusyChecked = BusyChecked != true);
        ToggleLoading = new(() => { _loading = !_loading; Changed(nameof(Loading)); });
        ToggleEnabled = new(() => { _enabled = !_enabled; Changed(nameof(Enabled)); });
        ToggleCommand = new(() => { _allowed = !_allowed; Activate.RaiseCanExecuteChanged(); Changed(nameof(Status)); });
    }
    private void Changed(string name) { PropertyChanged?.Invoke(this, new(name)); if (name != nameof(Status)) PropertyChanged?.Invoke(this, new(nameof(Status))); }
    public event PropertyChangedEventHandler? PropertyChanged;
}
public partial class RenderSampleSwitch
{
    public RenderSampleSwitchModel Model { get; } = new();
    public RenderSampleSwitch()
    {
        InitializeModule(); DataContext = Model;
        ThemeButton.Command = new Command(() => RequestedThemeVariant = RequestedThemeVariant.Equals(MicroSugar.Mxui.ThemeVariant.Dark) ? MicroSugar.Mxui.ThemeVariant.Light : MicroSugar.Mxui.ThemeVariant.Dark);
    }
}
