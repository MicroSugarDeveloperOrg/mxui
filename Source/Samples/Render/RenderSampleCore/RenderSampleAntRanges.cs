using System.ComponentModel;
using System.Collections.ObjectModel;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.RenderSample;

/// <summary>Shared, fully drawn MVVM examples for the existing radio and range controls.</summary>
public sealed class RenderSampleAntRanges : DrawingStack
{
    public AntRangeModel Model { get; } = new();
    public DrawingSlider? Slider { get; private set; }
    public DrawingProgressBar? Progress { get; private set; }
    public RenderSampleAntRanges(int section = 0)
    {
        Spacing = 16; ClipToBounds = false;
        if (section == 0)
        {
            Label("Radio 单选框 / Toggle 选择按钮", 24);
            Label("RadioGroup：普通单选 / 描边按钮 / 实心按钮。三个组合共用同一个 VM 选中值，方向键切换，Space 选中。");
            var primary = CreateRadioGroup();
            foreach (var appearance in new[] { "普通单选", "描边按钮", "实心按钮" })
            {
                Label(appearance);
                var group = appearance == "普通单选" ? primary : CreateRadioGroup();
                group.AutomationName = appearance;
                group.OptionType = appearance == "普通单选" ? DrawingRadioOptionType.Default : DrawingRadioOptionType.Button;
                group.ButtonStyle = appearance == "实心按钮" ? DrawingRadioButtonStyle.Solid : DrawingRadioButtonStyle.Outline;
                Children.Add(group);
            }
            Label("普通模型 + ObservableCollection：增删选项和条目属性变化自动同步。");
            var actions = new DrawingSpace { Spacing = 12, Wrap = true };
            actions.Children.Add(new DrawingButton { Content = "从 VM 切换城市", Command = Model.Next });
            actions.Children.Add(new DrawingButton { Content = "禁用 / 启用杭州", Command = Model.ToggleCity });
            actions.Children.Add(new DrawingButton { Content = "添加 / 移除成都", Command = Model.ChangeCities });
            var alternate = new DrawingControlTemplate(_ => new DrawingRadioGroupPresenter { Spacing = 24 },
                context => context.RegisterName("PART_ItemsPresenter", context.Root));
            actions.Children.Add(new DrawingButton
            {
                Content = "切换单选组模板",
                Command = new Command(() =>
                {
                    if (ReferenceEquals(primary.Template, alternate)) primary.ClearValue(DrawingTemplatedControl.TemplateProperty);
                    else primary.Template = alternate;
                })
            });
            Children.Add(actions);

            Label("按钮组合尺寸：Small 24 / Medium 32 / Large 40；首尾圆角与中间边框自动处理。");
            var sizes = new DrawingSpace { Spacing = 16, Wrap = true, ClipToBounds = false };
            foreach (var size in new[] { DrawingRadioSize.Small, DrawingRadioSize.Medium, DrawingRadioSize.Large })
                sizes.Children.Add(new DrawingRadioGroup { ItemsSource = new[] { "A", "B", "C" }, SelectedValue = "B", OptionType = DrawingRadioOptionType.Button, Size = size });
            Children.Add(sizes);
            Label("Block 等宽按钮组合"); var block = CreateRadioGroup(); block.OptionType = DrawingRadioOptionType.Button; block.IsBlock = true; Children.Add(block);
            Label("RTL 按钮组合"); var rtl = CreateRadioGroup(); rtl.OptionType = DrawingRadioOptionType.Button; rtl.FlowDirection = DrawingFlowDirection.RightToLeft; Children.Add(rtl);
            Label("纵向组合 / 整组禁用");
            var columns = new DrawingSpace { Spacing = 40, ClipToBounds = false };
            var vertical = CreateRadioGroup(); vertical.Orientation = Orientation.Vertical; columns.Children.Add(vertical);
            var disabledGroup = CreateRadioGroup(); disabledGroup.OptionType = DrawingRadioOptionType.Button; disabledGroup.IsEnabled = false; columns.Children.Add(disabledGroup); Children.Add(columns);
            var disabled = new DrawingSpace { Spacing = 20 }; disabled.Children.Add(new DrawingRadioButton { Content = "Disabled", IsEnabled = false }); disabled.Children.Add(new DrawingRadioButton { Content = "Checked disabled", IsEnabled = false, IsChecked = true }); Children.Add(disabled);
            var toggles = new DrawingSpace { Spacing = 16 }; foreach (var name in new[] { "solid", "outlined" }) { var toggle = new DrawingToggleButton { Content = name, IsChecked = true }; toggle.StyleClasses.Add(name); toggles.Children.Add(toggle); } Children.Add(toggles);
        }
        else if (section == 1)
        {
            Label("Slider 滑动输入条", 24); Label("空心滑块 · 悬停与焦点反馈 · 点击轨道定位 · 键盘、拖动和数值框共用同一个 VM。");
            Slider = new DrawingSlider(); BindValue(Slider); Children.Add(Slider);
            Label("双端范围 · Tab 在两端间移动 · 可拖动选中区间");
            var range = new DrawingSlider { IsRangeEnabled = true, IsRangeDragEnabled = true, TickFrequency = 5, IsSnapToTickEnabled = true };
            range.SetBinding(DrawingRangeBase.ValueProperty, new TypedBinding<AntRangeModel, double>(Model, m => m.Lower, nameof(AntRangeModel.Lower), BindingMode.TwoWay, (m, v) => m.Lower = v));
            range.SetBinding(DrawingSlider.UpperValueProperty, new TypedBinding<AntRangeModel, double>(Model, m => m.Upper, nameof(AntRangeModel.Upper), BindingMode.TwoWay, (m, v) => m.Upper = v));
            Children.Add(range);
            Children.Add(new DrawingSlider { IsRangeEnabled = true, Value = 25, UpperValue = 70, FlowDirection = DrawingFlowDirection.RightToLeft });
            var number = new DrawingNumericUpDown { Width = 160, Minimum = 0, Maximum = 100 }; number.SetBinding(DrawingNumericUpDown.ValueProperty, new TypedBinding<AntRangeModel, decimal?>(Model, static m => (decimal)m.Value, nameof(AntRangeModel.Value), BindingMode.TwoWay, static (m, v) => m.Value = (double)(v ?? 0))); Children.Add(number);
            Children.Add(new DrawingSlider { Minimum = 0, Maximum = 10, Value = 4, TickFrequency = 2, IsSnapToTickEnabled = true });
            Children.Add(new DrawingSlider { Value = 70, IsDirectionReversed = true }); Children.Add(new DrawingSlider { Value = 45, IsEnabled = false });
            Children.Add(new DrawingSlider { Orientation = Orientation.Vertical, Value = 40, HorizontalAlignment = HorizontalAlignment.Left });
        }
        else
        {
            Label("Progress 进度条", 24); Label("线形 / 小尺寸 / 成功 / 异常 / 活动 / 分段 / 圆形 / 仪表盘。修改 VM 数值观察进度过渡。");
            Progress = new DrawingProgressBar { ShowProgressText = true, AutomationName = "任务进度" }; BindValue(Progress); Children.Add(Progress);
            foreach (var state in new[] { "small", "success", "error", "active" }) { var p = new DrawingProgressBar { Value = state == "success" ? 100 : 65, ShowProgressText = true }; p.StyleClasses.Add(state); Children.Add(p); }
            var steps = new DrawingProgressBar { Value = 60, ShowProgressText = true }; ProgressAssist.SetSteps(steps, 10); Children.Add(steps);
            var shapes = new DrawingSpace { Spacing = 28, Wrap = true };
            foreach (var shape in new[] { "circle", "dashboard" }) { var p = new DrawingProgressBar { ShowProgressText = true }; p.StyleClasses.Add(shape); BindValue(p); shapes.Children.Add(p); } Children.Add(shapes);
            Label("成功进度段 / 渐变 / 内部文字 / 平直端点 / 圆形分段与缺口方向");
            var gradient = new LinearGradientBrush(new GradientStop(0, Color.FromHtml("#108ee9")), new GradientStop(1, Color.FromHtml("#87d068")));
            var success = new DrawingProgressBar { Value = 78, SuccessValue = 32 }; Children.Add(success);
            var inside = new DrawingProgressBar { Value = 78, Height = 32, Foreground = gradient, ProgressTextFormat = "已完成 {0:0}%" };
            ProgressAssist.SetStrokeThickness(inside, 28); ProgressAssist.SetTextPosition(inside, ProgressTextPosition.InsideCenter); Children.Add(inside);
            var flat = new DrawingProgressBar { Value = 65, Foreground = gradient }; ProgressAssist.SetLineCap(flat, ProgressLineCap.Butt); Children.Add(flat);
            var extra = new DrawingSpace { Spacing = 28, Wrap = true };
            foreach (var shape in new[] { ProgressShape.Circle, ProgressShape.Dashboard })
            {
                var ring = new DrawingProgressBar { Value = 75, SuccessValue = 25, Width = 120, Height = 120, Foreground = gradient };
                ProgressAssist.SetShape(ring, shape); ProgressAssist.SetSteps(ring, 16); ProgressAssist.SetGapPosition(ring, ProgressGapPosition.Right); extra.Children.Add(ring);
                var mini = new DrawingProgressBar { Value = 72, Width = 60, Height = 60, MinWidth = 60, Foreground = gradient }; mini.StyleClasses.Add("small"); ProgressAssist.SetShape(mini, shape); extra.Children.Add(mini);
            }
            Children.Add(extra);
            Children.Add(new DrawingProgressBar { IsIndeterminate = true, AutomationName = "正在计算进度" }); Children.Add(new DrawingButton { Content = "进度增加 / 重置", Command = Model.Advance });
        }
        var status = new DrawingTextBlock(); status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<AntRangeModel, string>(Model, static m => m.Status, nameof(AntRangeModel.Status))); Children.Add(status);
        Label("所有动效服从全局开关；禁用动效后仍可选择、输入和更新进度。");
    }
    private void BindValue(DrawingRangeBase c) => c.SetBinding(DrawingRangeBase.ValueProperty, new TypedBinding<AntRangeModel, double>(Model, static m => m.Value, nameof(AntRangeModel.Value), BindingMode.TwoWay, static (m, value) => m.Value = value));
    private DrawingRadioGroup CreateRadioGroup()
    {
        var group = new DrawingRadioGroup { ItemsSource = Model.Cities,
            ItemValueSelector = static item => ((RadioCityModel)item!).Id, ItemEnabledSelector = static item => ((RadioCityModel)item!).IsEnabled };
        group.SetBinding(DrawingRadioGroup.SelectedValueProperty, new TypedBinding<AntRangeModel, object?>(Model, static m => m.Selection,
            nameof(AntRangeModel.Selection), BindingMode.TwoWay, static (m, value) => { if (value is int index) m.Selection = index; }));
        return group;
    }
    private void Label(string text, double size = 14) => Children.Add(new DrawingTextBlock { Text = text, FontSize = size, Wrapping = TextLayoutWrapping.Wrap });
}
public sealed class AntRangeModel : INotifyPropertyChanged
{
    private double _lower = 20, _upper = 70;
    public double Lower { get => _lower; set { if (_lower == value) return; _lower = value; Changed(nameof(Lower)); } }
    public double Upper { get => _upper; set { if (_upper == value) return; _upper = value; Changed(nameof(Upper)); } }
    private double _value = 35; private int _selection;
    public double Value { get => _value; set { if (_value == value) return; _value = value; Changed(nameof(Value)); } }
    public int Selection { get => _selection; set { if (_selection == value) return; _selection = value; Changed(nameof(Selection)); } }
    public string Status => $"VM.Value={Value:0.##} · VM.Selection={Selection} · Range=[{Lower:0}, {Upper:0}]";
    public Command Next { get; }
    public Command Advance { get; }
    public ObservableCollection<RadioCityModel> Cities { get; } = new() { new(0, "北京"), new(1, "上海"), new(2, "杭州") };
    public Command ToggleCity { get; }
    public Command ChangeCities { get; }
    public AntRangeModel()
    {
        Next = new(() => Selection = (Selection + 1) % Cities.Count); Advance = new(() => Value = Value >= 100 ? 0 : Value + 10);
        ToggleCity = new(() => Cities[2].IsEnabled = !Cities[2].IsEnabled);
        ChangeCities = new(() => { if (Cities.Count == 3) Cities.Add(new(3, "成都")); else { if (Selection == 3) Selection = 0; Cities.RemoveAt(3); } });
    }
    private void Changed(string name) { PropertyChanged?.Invoke(this, new(name)); PropertyChanged?.Invoke(this, new(nameof(Status))); }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class RadioCityModel(int id, string label) : INotifyPropertyChanged
{
    public int Id { get; } = id;
    public string Label { get; } = label;
    private bool _enabled = true;
    public bool IsEnabled { get => _enabled; set { if (_enabled == value) return; _enabled = value; PropertyChanged?.Invoke(this, new(nameof(IsEnabled))); } }
    public override string ToString() => Label;
    public event PropertyChangedEventHandler? PropertyChanged;
}
