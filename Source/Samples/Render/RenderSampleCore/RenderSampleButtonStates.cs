using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Ordinary binding and command examples, shared by all Gallery platforms.</summary>
public sealed class RenderSampleButtonStates : DrawingStack
{
    public ButtonStatesModel Model { get; } = new();
    public RenderSampleButtonStates()
    {
        Spacing = 12;
        Children.Add(new DrawingTextBlock { Text = "ToggleButton：三态双向绑定；Space 松开 / Enter 按下切换" });
        var toggles = new DrawingSpace { Spacing = 12, Wrap = true };
        foreach (var label in new[] { "三态切换", "绑定镜像" })
        {
            var toggle = new DrawingToggleButton { Content = label, IsThreeState = true, Command = Model.Toggle };
            toggle.SetBinding(DrawingToggleButton.IsCheckedProperty, new TypedBinding<ButtonStatesModel, bool?>(Model,
                static m => m.Checked, nameof(ButtonStatesModel.Checked), BindingMode.TwoWay, static (m, value) => m.Checked = value));
            BindEnabled(toggle); toggles.Children.Add(toggle);
        }
        toggles.Children.Add(new DrawingToggleButton { Content = "二态切换" });
        toggles.Children.Add(new DrawingToggleButton { Content = "禁用切换", IsChecked = true, IsEnabled = false });
        Children.Add(toggles);
        var states = new DrawingSpace { Spacing = 12, Wrap = true };
        states.Children.Add(new DrawingButton { Content = "VM: false", Width = 130, Command = Model.Uncheck });
        states.Children.Add(new DrawingButton { Content = "VM: true", Width = 130, Command = Model.Check });
        states.Children.Add(new DrawingButton { Content = "VM: mixed", Width = 130, Command = Model.Mixed });
        Children.Add(states);
        Children.Add(new DrawingTextBlock { Text = "RepeatButton：按住鼠标 / Space / Enter 重复；移出暂停，释放或取消停止" });
        var repeats = new DrawingSpace { Spacing = 12, Wrap = true };
        var repeat = new DrawingRepeatButton { Content = "按住 +1", Width = 160, Delay = 400, Interval = 80, Command = Model.Repeat };
        BindEnabled(repeat); repeats.Children.Add(repeat);
        repeats.Children.Add(new DrawingRepeatButton { Content = "禁用重复", Width = 160, IsEnabled = false, Command = Model.Repeat });
        var pressRepeat = new DrawingRepeatButton { Content = "按下模式 +1", Width = 160, ClickMode = ClickMode.Press, Command = Model.Repeat };
        BindEnabled(pressRepeat); repeats.Children.Add(pressRepeat);
        Children.Add(repeats);
        var actions = new DrawingSpace { Spacing = 12, Wrap = true };
        actions.Children.Add(new DrawingButton { Content = "启用 / 禁用", Width = 170, Command = Model.ToggleEnabled });
        actions.Children.Add(new DrawingButton { Content = "允许 / 禁止命令", Width = 170, Command = Model.ToggleAllowed });
        actions.Children.Add(new DrawingButton { Content = "重置计数", Width = 170, Command = Model.Reset }); Children.Add(actions);
        var status = new DrawingTextBlock();
        status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<ButtonStatesModel, string>(Model,
            static m => m.Status, nameof(ButtonStatesModel.Status))); Children.Add(status);
    }
    private void BindEnabled(DrawingButton button) => button.SetBinding(DrawingControl.IsEnabledProperty,
        new TypedBinding<ButtonStatesModel, bool>(Model, static m => m.Enabled, nameof(ButtonStatesModel.Enabled)));
}

public sealed class ButtonStatesModel : INotifyPropertyChanged
{
    private bool? _checked = false;
    private bool _enabled = true, _allowed = true;
    private int _toggles, _repeats;
    public bool? Checked { get => _checked; set { if (_checked == value) return; _checked = value; Changed(nameof(Checked)); } }
    public bool Enabled => _enabled;
    public string Status => $"VM.Checked={Checked?.ToString().ToLowerInvariant() ?? "mixed"} · Toggle={_toggles} · Repeat={_repeats} · Enabled={Enabled} · CanExecute={_allowed}";
    public Command Toggle { get; }
    public Command Repeat { get; }
    public Command Check { get; }
    public Command Uncheck { get; }
    public Command Mixed { get; }
    public Command ToggleEnabled { get; }
    public Command ToggleAllowed { get; }
    public Command Reset { get; }
    public ButtonStatesModel()
    {
        Toggle = new(() => { _toggles++; Changed(nameof(Status)); }, () => _allowed);
        Repeat = new(() => { _repeats++; Changed(nameof(Status)); }, () => _allowed);
        Check = new(() => Checked = true); Uncheck = new(() => Checked = false); Mixed = new(() => Checked = null);
        ToggleEnabled = new(() => { _enabled = !_enabled; Changed(nameof(Enabled)); });
        ToggleAllowed = new(() => { _allowed = !_allowed; Toggle.RaiseCanExecuteChanged(); Repeat.RaiseCanExecuteChanged(); Changed(nameof(Status)); });
        Reset = new(() => { _toggles = _repeats = 0; Changed(nameof(Status)); });
    }
    private void Changed(string name) { PropertyChanged?.Invoke(this, new(name)); if (name != nameof(Status)) PropertyChanged?.Invoke(this, new(nameof(Status))); }
    public event PropertyChangedEventHandler? PropertyChanged;
}
