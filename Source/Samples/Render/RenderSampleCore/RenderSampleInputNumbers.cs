using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Ant Design InputNumber design, using the existing independent decimal editor contract.</summary>
public sealed class RenderSampleInputNumbers : DrawingStack
{
    public NumberExampleModel Model { get; } = new();
    public DrawingNumericUpDown Amount { get; }
    public RenderSampleInputNumbers()
    {
        Width = 1000; Spacing = 14; ClipToBounds = false; VerticalAlignment = VerticalAlignment.Top;
        Label("InputNumber 数字输入框 · DrawingNumericUpDown", 24);
        Label("Small 24 / Medium 32 / Large 40 · 悬停/聚焦展开箭头，点击或长按步进");
        var small = Number(1); InputNumberAssist.SetSize(small, InputSize.Small);
        var medium = Number(2); var large = Number(3); InputNumberAssist.SetSize(large, InputSize.Large); Row(small, medium, large);
        Label("Outlined / Filled / Borderless / Underlined");
        Row(new[] { InputVariant.Outlined, InputVariant.Filled, InputVariant.Borderless, InputVariant.Underlined }.Select(variant => { var n = Number(12.5m, 220); InputNumberAssist.SetVariant(n, variant); return n; }).ToArray());
        Label("Error / Warning / Read only / Disabled");
        var error = Number(5, 220); InputNumberAssist.SetStatus(error, InputStatus.Error);
        var warning = Number(5, 220); InputNumberAssist.SetStatus(warning, InputStatus.Warning);
        var readOnly = Number(5, 220); readOnly.IsReadOnly = true; var disabled = Number(5, 220); disabled.IsEnabled = false;
        Row(error, warning, readOnly, disabled);
        Label("金额 · decimal? 双向绑定普通 ViewModel；范围 0–10000，步长 0.25，精度 2");
        Amount = new DrawingNumericUpDown { Width = 340, Minimum = 0, Maximum = 10000, Increment = .25m, Precision = 2, CultureName = "zh-CN", Placeholder = "请输入金额" };
        Amount.SetBinding(DrawingNumericUpDown.ValueProperty, new TypedBinding<NumberExampleModel, decimal?>(Model, static m => m.Value, nameof(NumberExampleModel.Value), BindingMode.TwoWay, static (m, value) => m.Value = value));
        InputNumberAssist.SetPrefix(Amount, "¥"); InputNumberAssist.SetSuffix(Amount, "CNY"); Children.Add(Amount);
        var actions = new DrawingSpace { Spacing = 12, ClipToBounds = false };
        actions.Children.Add(new DrawingButton { Content = "ViewModel 赋值", Command = Model.Replace });
        actions.Children.Add(new DrawingButton { Content = "清空为 null", Command = Model.Clear });
        actions.Children.Add(new DrawingButton { Content = "+0.25 命令", Command = Amount.IncreaseCommand });
        actions.Children.Add(new DrawingButton { Content = "取消草稿", Command = Amount.CancelCommand }); Children.Add(actions);
        var status = new DrawingTextBlock(); status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<NumberExampleModel, string>(Model, static m => m.Status, nameof(NumberExampleModel.Status))); Children.Add(status);
        Label("精确小数 / 本地化格式 / 隐藏按钮 / 可选滚轮（聚焦后生效）");
        var precise = Number(.1234567890123456789012345678m, 300);
        var localized = Number(1234.5m, 220); localized.CultureName = "de-DE"; localized.FormatString = "N2";
        var noControls = Number(null, 220); noControls.Placeholder = "仅键盘步进"; InputNumberAssist.SetShowControls(noControls, false);
        var wheel = Number(10, 180); wheel.IsWheelEnabled = true; Row(precise, localized, noControls, wheel);
        Label("动效 · 默认悬停/聚焦渐显；悬停箭头占比 60% / 40%；后缀平滑避让");
        var auto = Number(12.5m, 340); InputNumberAssist.SetSuffix(auto, "CNY");
        var always = Number(12.5m, 340); InputNumberAssist.SetSuffix(always, "始终显示"); InputNumberAssist.SetAlwaysShowControls(always, true);
        Row(auto, always);
        Label("统一关闭动效或启用减少动态效果后直接切换；数值编辑和长按步进保持可用。");
        Label("Enter / 失焦提交，Esc 恢复已提交值；无效草稿保留原值并显示错误。滚轮默认关闭，IME 合成期间不步进。");
    }
    private static DrawingNumericUpDown Number(decimal? value, double width = 300) => new() { Width = width, Value = value };
    private void Label(string text, double size = 16) => Children.Add(new DrawingTextBlock { Text = text, FontSize = size });
    private void Row(params DrawingNumericUpDown[] fields)
    { var row = new DrawingSpace { Spacing = 20, Alignment = SpaceAlignment.Center, ClipToBounds = false, Margin = new Thickness(4) }; foreach (var field in fields) row.Children.Add(field); Children.Add(row); }
}

public sealed class NumberExampleModel : INotifyPropertyChanged
{
    private decimal? _value = 12.5m;
    public decimal? Value { get => _value; set { if (_value == value) return; _value = value; PropertyChanged?.Invoke(this, new(nameof(Value))); PropertyChanged?.Invoke(this, new(nameof(Status))); } }
    public string Status => "ViewModel.Value = " + (Value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null");
    public Command Replace { get; }
    public Command Clear { get; }
    public NumberExampleModel() { Replace = new Command(() => Value = 88.75m); Clear = new Command(() => Value = null); }
    public event PropertyChangedEventHandler? PropertyChanged;
}
