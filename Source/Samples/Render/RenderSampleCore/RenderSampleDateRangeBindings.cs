using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Ordinary independent endpoint bindings, commands and a range calendar.</summary>
public sealed class RenderSampleDateRangeBindings : DrawingStack
{
    public DateRangeBindingModel Model { get; } = new();
    public DrawingDateRangePicker Picker { get; }
    public RenderSampleDateRangeBindings()
    {
        Spacing = 10;
        Children.Add(new DrawingTextBlock { Text = "DateRangePicker 双向绑定 · Tab 切换起止日期，F4 / Alt+↓ 打开；两次选择范围，Esc 返回原编辑器；11 月 18 日禁用", Wrapping = Rendering.TextLayoutWrapping.Wrap });
        Picker = new() { Width = 460, CultureName = "en-US", DisplayDateStart = new(2026, 1, 1), DisplayDateEnd = new(2027, 12, 31) };
        Picker.BlackoutDates.Add(new(new(2026, 11, 18), new(2026, 11, 18)));
        Picker.SetBinding(DrawingDateRangePicker.StartDateProperty, new TypedBinding<DateRangeBindingModel, DateTime?>(Model, static m => m.Start, nameof(Model.Start), BindingMode.TwoWay, static (m, v) => m.Start = v));
        Picker.SetBinding(DrawingDateRangePicker.EndDateProperty, new TypedBinding<DateRangeBindingModel, DateTime?>(Model, static m => m.End, nameof(Model.End), BindingMode.TwoWay, static (m, v) => m.End = v));
        Picker.SetBinding(DrawingPickerBase.IsDropDownOpenProperty, new TypedBinding<DateRangeBindingModel, bool>(Model, static m => m.Open, nameof(Model.Open), BindingMode.TwoWay, static (m, v) => m.Open = v));
        Picker.SetBinding(DrawingControl.IsEnabledProperty, new TypedBinding<DateRangeBindingModel, bool>(Model, static m => m.Enabled, nameof(Model.Enabled)));
        Picker.SetBinding(DrawingPickerBase.IsReadOnlyProperty, new TypedBinding<DateRangeBindingModel, bool>(Model, static m => m.ReadOnly, nameof(Model.ReadOnly)));
        Children.Add(Picker);
        var actions = new DrawingSpace { Spacing = 10, Wrap = true };
        actions.Children.Add(new DrawingButton { Width = 140, Content = "VM 设置范围", Command = Model.SetRange });
        actions.Children.Add(new DrawingButton { Width = 140, Content = "VM 清空起日", Command = Model.ClearStart });
        actions.Children.Add(new DrawingButton { Width = 140, Content = "VM 清空止日", Command = Model.ClearEnd });
        actions.Children.Add(new DrawingButton { Width = 140, Content = "VM 清空范围", Command = Model.ClearRange });
        actions.Children.Add(new DrawingButton { Width = 140, Content = "范围禁用 / 启用", Command = Model.ToggleEnabled });
        actions.Children.Add(new DrawingButton { Width = 140, Content = "范围只读 / 可编辑", Command = Model.ToggleReadOnly });
        Children.Add(actions);
        var status = new DrawingTextBlock { Wrapping = Rendering.TextLayoutWrapping.Wrap };
        status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<DateRangeBindingModel, string>(Model, static m => m.Status, nameof(Model.Status)));
        Children.Add(status);
    }
}
public sealed class DateRangeBindingModel : INotifyPropertyChanged
{
    private DateTime? _start = new(2026, 11, 16), _end = new(2026, 11, 17);
    private bool _open, _enabled = true, _readOnly;
    public DateTime? Start { get => _start; set { if (_start != value) { _start = value; Changed(nameof(Start)); } } }
    public DateTime? End { get => _end; set { if (_end != value) { _end = value; Changed(nameof(End)); } } }
    public bool Open { get => _open; set { if (_open != value) { _open = value; Changed(nameof(Open)); } } }
    public bool Enabled { get => _enabled; set { _enabled = value; Changed(nameof(Enabled)); } }
    public bool ReadOnly { get => _readOnly; set { _readOnly = value; Changed(nameof(ReadOnly)); } }
    public string Status => $"Start={Start?.ToString("yyyy-MM-dd") ?? "null"}; End={End?.ToString("yyyy-MM-dd") ?? "null"} · Popup={Open} · Enabled={Enabled} · ReadOnly={ReadOnly}";
    public Command SetRange { get; }
    public Command ClearStart { get; }
    public Command ClearEnd { get; }
    public Command ClearRange { get; }
    public Command ToggleEnabled { get; }
    public Command ToggleReadOnly { get; }
    public DateRangeBindingModel()
    {
        SetRange = new(() => { Start = new(2026, 12, 5); End = new(2026, 12, 9); });
        ClearStart = new(() => Start = null); ClearEnd = new(() => End = null);
        ClearRange = new(() => { Start = null; End = null; });
        ToggleEnabled = new(() => Enabled = !Enabled); ToggleReadOnly = new(() => ReadOnly = !ReadOnly);
    }
    private void Changed(string name) { PropertyChanged?.Invoke(this, new(name)); PropertyChanged?.Invoke(this, new(nameof(Status))); }
    public event PropertyChangedEventHandler? PropertyChanged;
}
