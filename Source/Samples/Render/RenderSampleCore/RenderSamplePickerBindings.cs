using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Ordinary business bindings shared by the date/time Gallery pages.</summary>
public sealed class RenderSamplePickerBindings : DrawingStack
{
    public PickerBindingModel Model { get; }
    public DrawingPickerBase Picker { get; }
    public RenderSamplePickerBindings(bool time)
    {
        Spacing = 10; Model = new(time);
        Children.Add(new DrawingTextBlock { Text = "双向绑定 · F4 / Alt+↓ 打开，Enter 提交，Esc 关闭；VM 更新、禁用与只读", Wrapping = Rendering.TextLayoutWrapping.Wrap });
        if (time)
        {
            var picker = new DrawingTimePicker { Width = 320, CultureName = "en-US", UseSeconds = true,
                MinuteIncrement = 5, SecondIncrement = 10, DisabledHours = h => h == 14, PlaceholderText = "HH:mm:ss" };
            picker.SetBinding(DrawingTimePicker.SelectedTimeProperty, new TypedBinding<PickerBindingModel, TimeSpan?>(Model, static m => m.Time, nameof(Model.Time), BindingMode.TwoWay, static (m, v) => m.Time = v));
            Picker = picker;
        }
        else
        {
            var picker = new DrawingDatePicker { Width = 320, CultureName = "en-US",
                DisplayDateStart = new(2026, 1, 1), DisplayDateEnd = new(2027, 12, 31), DisabledDate = static d => d.Day == 18, PlaceholderText = "yyyy-MM-dd" };
            picker.SetBinding(DrawingDatePicker.SelectedDateProperty, new TypedBinding<PickerBindingModel, DateTime?>(Model, static m => m.Date, nameof(Model.Date), BindingMode.TwoWay, static (m, v) => m.Date = v));
            Picker = picker;
        }
        Picker.SetBinding(DrawingPickerBase.IsDropDownOpenProperty, new TypedBinding<PickerBindingModel, bool>(Model, static m => m.Open, nameof(Model.Open), BindingMode.TwoWay, static (m, v) => m.Open = v));
        Picker.SetBinding(DrawingControl.IsEnabledProperty, new TypedBinding<PickerBindingModel, bool>(Model, static m => m.Enabled, nameof(Model.Enabled)));
        Picker.SetBinding(DrawingPickerBase.IsReadOnlyProperty, new TypedBinding<PickerBindingModel, bool>(Model, static m => m.ReadOnly, nameof(Model.ReadOnly)));
        Children.Add(Picker);
        var actions = new DrawingSpace { Spacing = 10, Wrap = true };
        actions.Children.Add(new DrawingButton { Width = 140, Content = time ? "VM 设置时间" : "VM 设置日期", Command = Model.SetValue });
        actions.Children.Add(new DrawingButton { Width = 140, Content = time ? "VM 清空时间" : "VM 清空日期", Command = Model.Clear });
        actions.Children.Add(new DrawingButton { Width = 140, Content = "禁用 / 启用", Command = Model.ToggleEnabled });
        actions.Children.Add(new DrawingButton { Width = 140, Content = "只读 / 可编辑", Command = Model.ToggleReadOnly });
        Children.Add(actions);
        var state = new DrawingTextBlock { Wrapping = Rendering.TextLayoutWrapping.Wrap };
        state.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<PickerBindingModel, string>(Model, static m => m.Status, nameof(Model.Status))); Children.Add(state);
    }
}
public sealed class PickerBindingModel : INotifyPropertyChanged
{
    private readonly bool _time;
    private DateTime? _date = new(2026, 11, 16); private TimeSpan? _value = new(13, 30, 0);
    private bool _enabled = true, _readOnly, _open;
    public DateTime? Date { get => _date; set { if (_date == value) return; _date = value; Changed(nameof(Date)); } }
    public TimeSpan? Time { get => _value; set { if (_value == value) return; _value = value; Changed(nameof(Time)); } }
    public bool Enabled { get => _enabled; set { _enabled = value; Changed(nameof(Enabled)); } }
    public bool ReadOnly { get => _readOnly; set { _readOnly = value; Changed(nameof(ReadOnly)); } }
    public bool Open { get => _open; set { _open = value; Changed(nameof(Open)); } }
    public string Status => (_time ? $"SelectedTime={Time?.ToString() ?? "null"}" : $"SelectedDate={Date?.ToString("yyyy-MM-dd") ?? "null"}") + $" · Popup={Open} · Enabled={Enabled} · ReadOnly={ReadOnly}";
    public Command SetValue { get; }
    public Command Clear { get; }
    public Command ToggleEnabled { get; }
    public Command ToggleReadOnly { get; }
    public PickerBindingModel(bool time)
    {
        _time = time;
        SetValue = new(() => { if (_time) Time = new(9, 45, 20); else Date = new(2026, 12, 5); });
        Clear = new(() => { if (_time) Time = null; else Date = null; });
        ToggleEnabled = new(() => Enabled = !Enabled); ToggleReadOnly = new(() => ReadOnly = !ReadOnly);
    }
    private void Changed(string name) { PropertyChanged?.Invoke(this, new(name)); PropertyChanged?.Invoke(this, new(nameof(Status))); }
    public event PropertyChangedEventHandler? PropertyChanged;
}
