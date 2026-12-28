using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleColorPickers : DrawingStack
{
    public ColorPickerExampleModel Model { get; } = new();
    public DrawingColorPicker BoundPicker { get; }
    public DrawingColorPicker GradientPicker { get; }
    public RenderSampleColorPickers()
    {
        Spacing = 16;
        Label("独立颜色输入：二维光谱、Hue / Alpha 滑条、渐变轨道共享普通 VM；方向键调整，拖动选色／色标。");
        var inputCommands = Row();
        inputCommands.Children.Add(new DrawingButton { Content = "VM 设置紫色", Command = Model.SetPurple });
        inputCommands.Children.Add(new DrawingButton { Content = "颜色禁用 / 启用", Command = Model.ToggleEnabled });
        inputCommands.Children.Add(new DrawingButton { Content = "颜色只读 / 可编辑", Command = Model.ToggleReadOnly });
        inputCommands.Children.Add(new DrawingButton { Content = "VM 还原渐变", Command = Model.RestoreGradient });
        var colorInputs = Row();
        var spectrum = new DrawingColorSpectrum { Width = 280, Height = 160, AutomationName = "绑定颜色光谱" };
        spectrum.SetBinding(DrawingColorSpectrum.SelectedColorProperty, new TypedBinding<ColorPickerExampleModel, Color>(Model, static m => m.Color, nameof(Model.Color), BindingMode.TwoWay, static (m, v) => m.Color = v));
        spectrum.SetBinding(DrawingControl.IsEnabledProperty, new TypedBinding<ColorPickerExampleModel, bool>(Model, static m => m.Enabled, nameof(Model.Enabled)));
        spectrum.SetBinding(DrawingColorSpectrum.IsReadOnlyProperty, new TypedBinding<ColorPickerExampleModel, bool>(Model, static m => m.ReadOnly, nameof(Model.ReadOnly)));
        colorInputs.Children.Add(spectrum);
        var tracks = new DrawingStack { Spacing = 16, Width = 300 }; colorInputs.Children.Add(tracks);
        foreach (var component in new[] { ColorComponent.Hue, ColorComponent.Alpha })
        {
            var slider = new DrawingColorSlider { Component = component, Width = 300, Height = 32, AutomationName = "绑定颜色 " + component };
            slider.SetBinding(DrawingColorSlider.SelectedColorProperty, new TypedBinding<ColorPickerExampleModel, Color>(Model, static m => m.Color, nameof(Model.Color), BindingMode.TwoWay, static (m, v) => m.Color = v));
            slider.SetBinding(DrawingControl.IsEnabledProperty, new TypedBinding<ColorPickerExampleModel, bool>(Model, static m => m.Editable, nameof(Model.Editable)));
            tracks.Children.Add(slider);
        }
        var gradient = new DrawingColorGradientBar { Width = 300, Height = 32, AutomationName = "绑定渐变轨道" };
        gradient.SetBinding(DrawingColorGradientBar.GradientProperty, new TypedBinding<ColorPickerExampleModel, LinearGradientBrush>(Model, static m => m.Gradient, nameof(Model.Gradient), BindingMode.TwoWay, static (m, v) => m.Gradient = v));
        gradient.SetBinding(DrawingColorGradientBar.SelectedIndexProperty, new TypedBinding<ColorPickerExampleModel, int>(Model, static m => m.SelectedStop, nameof(Model.SelectedStop), BindingMode.TwoWay, static (m, v) => m.SelectedStop = v));
        gradient.SetBinding(DrawingControl.IsEnabledProperty, new TypedBinding<ColorPickerExampleModel, bool>(Model, static m => m.Enabled, nameof(Model.Enabled)));
        gradient.SetBinding(DrawingColorGradientBar.IsReadOnlyProperty, new TypedBinding<ColorPickerExampleModel, bool>(Model, static m => m.ReadOnly, nameof(Model.ReadOnly)));
        tracks.Children.Add(gradient);
        var inputStatus = new DrawingTextBlock { Wrapping = TextLayoutWrapping.Wrap };
        inputStatus.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<ColorPickerExampleModel, string>(Model, static m => m.InputStatus, nameof(Model.InputStatus))); Children.Add(inputStatus);
        Label("ColorPicker：紧凑色块触发器、可选文字、三种尺寸；点击色块打开面板。");
        var sizes = Row();
        foreach (var size in new[] { InputSize.Small, InputSize.Medium, InputSize.Large })
        { var picker = Create(); PickerAssist.SetSize(picker, size); sizes.Children.Add(picker); }
        var text = Create(); ColorPickerAssist.SetShowText(text, true); sizes.Children.Add(text);
        var custom = Create(); ColorPickerAssist.SetShowText(custom, true); ColorPickerAssist.SetText(custom, "品牌主色"); sizes.Children.Add(custom);
        Label("HEX / RGB / HSB：切换格式保持原始颜色精度；面板内可编辑通道与透明度。");
        var formats = Row();
        foreach (var format in new[] { DrawingColorFormat.Hex, DrawingColorFormat.Rgb, DrawingColorFormat.Hsb })
        { var picker = Create(); picker.Format = format; ColorPickerAssist.SetShowText(picker, true); formats.Children.Add(picker); }
        Label("禁用、只读、关闭透明度编辑、锁定格式、悬停触发。");
        var states = Row();
        var disabled = Create(); disabled.IsEnabled = false; states.Children.Add(disabled);
        var readOnly = Create(); readOnly.IsReadOnly = true; states.Children.Add(readOnly);
        var opaque = Create(); opaque.IsAlphaEnabled = false; ColorPickerAssist.SetShowText(opaque, true); states.Children.Add(opaque);
        var locked = Create(); locked.Format = DrawingColorFormat.Rgb; locked.IsFormatReadOnly = true; ColorPickerAssist.SetShowText(locked, true); states.Children.Add(locked);
        var hover = Create(); hover.Trigger = DrawingColorPickerTrigger.Hover; ColorPickerAssist.SetShowText(hover, true); ColorPickerAssist.SetText(hover, "悬停选择"); states.Children.Add(hover);
        Label("MVVM：颜色、清除状态和弹层开关均可双向绑定；清除与完全透明是不同状态。");
        BoundPicker = Create(); BoundPicker.AllowClear = true; ColorPickerAssist.SetShowText(BoundPicker, true);
        BoundPicker.SetBinding(DrawingColorPicker.SelectedColorProperty, new TypedBinding<ColorPickerExampleModel, Color>(Model, m => m.Color, nameof(ColorPickerExampleModel.Color), BindingMode.TwoWay, (m, v) => m.Color = v));
        BoundPicker.SetBinding(DrawingColorPicker.IsClearedProperty, new TypedBinding<ColorPickerExampleModel, bool>(Model, m => m.IsCleared, nameof(ColorPickerExampleModel.IsCleared), BindingMode.TwoWay, (m, v) => m.IsCleared = v));
        BoundPicker.SetBinding(DrawingPickerBase.IsDropDownOpenProperty, new TypedBinding<ColorPickerExampleModel, bool>(Model, m => m.Open, nameof(ColorPickerExampleModel.Open), BindingMode.TwoWay, (m, v) => m.Open = v));
        BoundPicker.SetBinding(DrawingControl.IsEnabledProperty, new TypedBinding<ColorPickerExampleModel, bool>(Model, static m => m.Enabled, nameof(Model.Enabled)));
        BoundPicker.SetBinding(DrawingPickerBase.IsReadOnlyProperty, new TypedBinding<ColorPickerExampleModel, bool>(Model, static m => m.ReadOnly, nameof(Model.ReadOnly)));
        Row().Children.Add(BoundPicker);
        var commands = Row(); commands.Children.Add(new DrawingButton { Content = "还原品牌色", Command = Model.Restore }); commands.Children.Add(new DrawingButton { Content = "打开颜色面板", Command = Model.OpenPicker });
        commands.Children.Add(new DrawingButton { Content = "VM 设置紫色", Command = Model.SetPurple });
        commands.Children.Add(new DrawingButton { Content = "颜色禁用 / 启用", Command = Model.ToggleEnabled });
        commands.Children.Add(new DrawingButton { Content = "颜色只读 / 可编辑", Command = Model.ToggleReadOnly });
        var status = new DrawingTextBlock(); status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<ColorPickerExampleModel, string>(Model, m => m.Status, nameof(ColorPickerExampleModel.Status))); Children.Add(status);
        Label("渐变：可切换单色／渐变；点击轨道增加色标，拖动色标或按方向键移动，Delete 删除（至少保留两个）。");
        GradientPicker = Create(); GradientPicker.AllowGradient = true; GradientPicker.Mode = DrawingColorPickerMode.Gradient; ColorPickerAssist.SetShowText(GradientPicker, true);
        GradientPicker.SetBinding(DrawingColorPicker.GradientProperty, new TypedBinding<ColorPickerExampleModel, LinearGradientBrush>(Model, m => m.Gradient, nameof(ColorPickerExampleModel.Gradient), BindingMode.TwoWay, (m, v) => m.Gradient = v));
        Row().Children.Add(GradientPicker);
        Label("内联面板：同一组功能和 MVVM 接口，也能独立更换模板。");
        Children.Add(new DrawingColorView { SelectedColor = Color.FromHtml("#1677FF"), Palette = AntDesignPalette.CreatePresetPalette(), AllowClear = true, AllowGradient = true });
    }
    private static DrawingColorPicker Create() => new() { SelectedColor = Color.FromHtml("#1677FF"), Palette = AntDesignPalette.CreatePresetPalette() };
    private void Label(string text) => Children.Add(new DrawingTextBlock { Text = text, Wrapping = TextLayoutWrapping.Wrap });
    private DrawingWrapPanel Row() { var row = new DrawingWrapPanel { ItemSpacing = 12, LineSpacing = 12 }; Children.Add(row); return row; }
}

public sealed class ColorPickerExampleModel : INotifyPropertyChanged
{
    private Color _color = Color.FromHtml("#1677FF");
    private bool _cleared, _open, _enabled = true, _readOnly;
    private int _selectedStop;
    private LinearGradientBrush _gradient = new(Color.FromHtml("#1677FF"), Color.FromHtml("#87D068"));
    public Color Color { get => _color; set { _color = value; Notify(nameof(Color)); } }
    public bool IsCleared { get => _cleared; set { _cleared = value; Notify(nameof(IsCleared)); } }
    public bool Open { get => _open; set { _open = value; Notify(nameof(Open)); } }
    public bool Enabled { get => _enabled; set { _enabled = value; Notify(nameof(Enabled)); Notify(nameof(Editable)); OpenPicker.RaiseCanExecuteChanged(); } }
    public bool ReadOnly { get => _readOnly; set { _readOnly = value; Notify(nameof(ReadOnly)); Notify(nameof(Editable)); OpenPicker.RaiseCanExecuteChanged(); } }
    public bool Editable => Enabled && !ReadOnly;
    public int SelectedStop { get => _selectedStop; set { _selectedStop = value; Notify(nameof(SelectedStop)); } }
    public LinearGradientBrush Gradient { get => _gradient; set { _gradient = value; Notify(nameof(Gradient)); } }
    public string Status => $"Color = {Color.ToHtml()}，Cleared = {IsCleared}，Open = {Open}，Enabled = {Enabled}，ReadOnly = {ReadOnly}";
    public string InputStatus => $"{Status}；Gradient stops = {Gradient.GradientStops.Count}，Selected = {Math.Min(SelectedStop, Gradient.GradientStops.Count - 1)}，Offset = {Gradient.GradientStops[Math.Min(SelectedStop, Gradient.GradientStops.Count - 1)].Offset:F2}";
    public Command Restore { get; }
    public Command OpenPicker { get; }
    public Command SetPurple { get; }
    public Command ToggleEnabled { get; }
    public Command ToggleReadOnly { get; }
    public Command RestoreGradient { get; }
    public ColorPickerExampleModel()
    {
        Restore = new(() => { IsCleared = false; Color = Color.FromHtml("#1677FF"); }); OpenPicker = new(() => Open = true, () => Enabled && !ReadOnly);
        SetPurple = new(() => { IsCleared = false; Color = Color.FromHtml("#663399"); });
        ToggleEnabled = new(() => Enabled = !Enabled); ToggleReadOnly = new(() => ReadOnly = !ReadOnly);
        RestoreGradient = new(() => { Gradient = new LinearGradientBrush(Colors.Red, Colors.Blue); SelectedStop = 0; });
    }
    private void Notify(string name) { PropertyChanged?.Invoke(this, new(name)); PropertyChanged?.Invoke(this, new(nameof(Status))); PropertyChanged?.Invoke(this, new(nameof(InputStatus))); }
    public event PropertyChangedEventHandler? PropertyChanged;
}
