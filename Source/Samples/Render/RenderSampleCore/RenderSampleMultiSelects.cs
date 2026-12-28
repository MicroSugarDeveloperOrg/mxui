using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleMultiSelects : DrawingStack
{
    public MultiSelectSampleModel Model { get; } = new();
    public DrawingMultiSelect Main { get; }
    public DrawingMultiSelect TagsInput { get; }
    public RenderSampleMultiSelects()
    {
        Spacing = 16; Label("MultiSelect 多选与标签输入", 24);
        Label("搜索文字与选中值独立；点击候选项选中或取消，选择后继续打开；关闭标签保留当前下拉状态。");
        Label("普通模型 + 集合 + SelectedValues 双向绑定");
        Main = Cities(); Main.AutomationName = "城市多选";
        Main.SetBinding(DrawingControl.IsEnabledProperty, new TypedBinding<MultiSelectSampleModel, bool>(Model, static m => m.IsEnabled, nameof(MultiSelectSampleModel.IsEnabled)));
        Main.SetBinding(DrawingMultiSelect.SearchTextProperty, new TypedBinding<MultiSelectSampleModel, string>(Model, static m => m.Query, nameof(MultiSelectSampleModel.Query), BindingMode.TwoWay, static (m, value) => m.Query = value));
        Main.SetBinding(DrawingMultiSelect.IsDropDownOpenProperty, new TypedBinding<MultiSelectSampleModel, bool>(Model, static m => m.IsOpen, nameof(MultiSelectSampleModel.IsOpen), BindingMode.TwoWay, static (m, value) => m.IsOpen = value));
        Children.Add(Main);
        var status = new DrawingTextBlock(); status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<MultiSelectSampleModel, string>(Model, static m => m.Status, nameof(MultiSelectSampleModel.Status))); Children.Add(status);
        var actions = new DrawingSpace { Orientation = Orientation.Horizontal, Spacing = 12, Wrap = true };
        actions.Children.Add(new DrawingButton { Content = "VM 切换选中值", Command = Model.ChangeSelection });
        actions.Children.Add(new DrawingButton { Content = "VM 增删集合值", Command = Model.MutateSelection });
        actions.Children.Add(new DrawingButton { Content = "禁用 / 启用多选", Command = Model.ToggleControl });
        actions.Children.Add(new DrawingButton { Content = "修改候选文字", Command = Model.Rename });
        actions.Children.Add(new DrawingButton { Content = "禁用 / 启用杭州", Command = Model.ToggleEnabled });
        actions.Children.Add(new DrawingButton { Content = "增删候选", Command = Model.ChangeOptions }); Children.Add(actions);
        Label("标签模式：Enter 创建；粘贴或输入逗号、分号自动分词；空输入时 Backspace 删除最后一个可移除标签。");
        TagsInput = new DrawingMultiSelect { AutomationName = "技术标签", Width = 520, Mode = DrawingMultiSelectMode.Tags, ItemsSource = new[] { "Native", "Skia", "MVVM", "AOT" }, TokenSeparators = new[] { ",", ";", "，", "；" }, PlaceholderText = "输入标签并按 Enter" };
        TagsInput.SetBinding(DrawingMultiSelect.SelectedValuesProperty, new TypedBinding<MultiSelectSampleModel, IReadOnlyList<object?>>(Model, static m => m.Tags, nameof(MultiSelectSampleModel.Tags), BindingMode.TwoWay, static (m, value) => m.Tags = value)); Children.Add(TagsInput);
        Label("固定最多显示 2 个标签 / 按宽度响应式折叠；悬停 +N 查看隐藏项。");
        var fixedCount = Cities(false); fixedCount.MaxTagCount = 2; fixedCount.MaxTagTextLength = 4; fixedCount.SelectedValues = new object?[] { "beijing", "shanghai", "hangzhou", "shenzhen", "suzhou" }; Children.Add(fixedCount);
        var responsive = Cities(false); responsive.Width = 360; responsive.IsResponsiveTagCount = true; responsive.SelectedValues = new object?[] { "beijing", "shanghai", "hangzhou", "shenzhen", "suzhou" }; Children.Add(responsive);
        Label("三种尺寸 / 自动换行");
        var sizes = new DrawingSpace { Spacing = 12, Wrap = true, ClipToBounds = false };
        foreach (var size in new[] { InputSize.Small, InputSize.Medium, InputSize.Large })
        {
            var select = new DrawingMultiSelect { Width = 260, ItemsSource = new[] { "Apple", "Pear", "Orange" }, SelectedValues = new object?[] { "Apple", "Pear" } };
            MultiSelectAssist.SetSize(select, size); sizes.Children.Add(select);
        }
        Children.Add(sizes);
        Label("Outlined / Filled / Borderless / Underlined / 校验状态");
        var variants = new DrawingSpace { Spacing = 12, Wrap = true, ClipToBounds = false };
        foreach (var variant in new[] { InputVariant.Outlined, InputVariant.Filled, InputVariant.Borderless, InputVariant.Underlined })
        { var select = new DrawingMultiSelect { Width = 240, ItemsSource = new[] { "A", "B", "C" }, SelectedValues = new object?[] { "A" } }; MultiSelectAssist.SetVariant(select, variant); variants.Children.Add(select); } Children.Add(variants);
        var warning = Cities(); MultiSelectAssist.SetStatus(warning, InputStatus.Warning); Children.Add(warning);
        Label("禁用项不可逐项移除 / 整组禁用 / 无搜索 / RTL");
        var disabled = Cities(); disabled.AutomationName = "禁用多选"; disabled.IsEnabled = false; Children.Add(disabled);
        var noSearch = new DrawingMultiSelect { AutomationName = "无搜索多选", Width = 420, IsSearchEnabled = false, ItemsSource = new[] { "A", "B", "C" }, SelectedValues = new object?[] { "A" }, PlaceholderText = "选择多个项目" }; Children.Add(noSearch);
        var rtl = Cities(); rtl.FlowDirection = DrawingFlowDirection.RightToLeft; Children.Add(rtl);
        Label("最多选择 3 项；已选项仍可取消 / 隐藏已选候选");
        var limited = new DrawingMultiSelect { Width = 420, ItemsSource = new[] { "A", "B", "C", "D", "E" }, SelectedValues = new object?[] { "A", "B" }, MaxSelectionCount = 3 }; Children.Add(limited);
        var hidden = Cities(); hidden.HideSelectedOptions = true; Children.Add(hidden);
        Label("自定义数据模板 / 5,000 个候选虚拟化");
        var custom = Cities(); custom.ItemTemplate = new DrawingDataTemplate(item =>
        {
            var text = new DrawingTextBlock();
            if (item is MultiSelectCity city) text.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<MultiSelectCity, string>(city, static model => "● " + model.Label, nameof(MultiSelectCity.Label)));
            else text.Text = item?.ToString();
            return text;
        }); custom.SelectionItemTemplate = custom.ItemTemplate; Children.Add(custom);
        Children.Add(new DrawingMultiSelect { AutomationName = "五千候选多选", Width = 520, ItemsSource = Enumerable.Range(1, 5000).Select(i => "Item " + i).ToArray(), SelectedValues = new object?[] { "Item 2", "Item 4000" }, PlaceholderText = "搜索 5,000 个候选", MaxTagCount = 2 });
    }
    private DrawingMultiSelect Cities(bool bind = true)
    {
        var select = new DrawingMultiSelect { Width = 520, ItemsSource = Model.Cities, PlaceholderText = "请选择城市（可搜索）",
            ItemValueSelector = static item => ((MultiSelectCity)item!).Id, TextSelector = static item => ((MultiSelectCity)item!).Label, ItemEnabledSelector = static item => ((MultiSelectCity)item!).IsEnabled };
        if (bind) select.SetBinding(DrawingMultiSelect.SelectedValuesProperty, new TypedBinding<MultiSelectSampleModel, IReadOnlyList<object?>>(Model, static m => m.Values, nameof(MultiSelectSampleModel.Values), BindingMode.TwoWay, static (m, value) => m.Values = value));
        return select;
    }
    private void Label(string text, double size = 14) => Children.Add(new DrawingTextBlock { Text = text, FontSize = size, Wrapping = MicroSugar.Mxui.Rendering.TextLayoutWrapping.Wrap });
}

public sealed class MultiSelectSampleModel : INotifyPropertyChanged
{
    public ObservableCollection<MultiSelectCity> Cities { get; } = new() { new("beijing", "北京"), new("shanghai", "上海"), new("hangzhou", "杭州", false), new("shenzhen", "深圳"), new("suzhou", "苏州"), new("chengdu", "成都") };
    private IReadOnlyList<object?> _values = new object?[] { "beijing", "shanghai" }, _tags = new object?[] { "Native", "MVVM" };
    public IReadOnlyList<object?> Values { get => _values; set { if (_values is ObservableCollection<object?> old) old.CollectionChanged -= ValuesChanged;
        _values = value; if (_values is ObservableCollection<object?> current) current.CollectionChanged += ValuesChanged; Changed(nameof(Values)); } }
    public IReadOnlyList<object?> Tags { get => _tags; set { _tags = value; Changed(nameof(Tags)); } }
    private bool _enabled = true, _open; private string _query = "";
    public bool IsEnabled { get => _enabled; set { _enabled = value; Changed(nameof(IsEnabled)); } }
    public bool IsOpen { get => _open; set { _open = value; Changed(nameof(IsOpen)); } }
    public string Query { get => _query; set { _query = value; Changed(nameof(Query)); } }
    public string Status => $"Values=[{string.Join(", ", Values)}] · Tags=[{string.Join(", ", Tags)}]\nQuery={Query} · Popup={IsOpen} · Enabled={IsEnabled}";
    private void ValuesChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => Changed(nameof(Status));
    public Command ChangeSelection { get; }
    public Command MutateSelection { get; }
    public Command ToggleControl { get; }
    public Command Rename { get; }
    public Command ToggleEnabled { get; }
    public Command ChangeOptions { get; }
    public MultiSelectSampleModel()
    {
        ChangeSelection = new(() => Values = Values.Contains("shenzhen") ? new object?[] { "beijing", "shanghai" } : new object?[] { "shenzhen", "suzhou" });
        MutateSelection = new(() => { if (Values is not ObservableCollection<object?>) Values = new ObservableCollection<object?>(Values);
            var values = (ObservableCollection<object?>)Values; if (values.Contains("chengdu")) values.Remove("chengdu"); else values.Add("chengdu"); });
        ToggleControl = new(() => IsEnabled = !IsEnabled);
        Rename = new(() => Cities[0].Label = Cities[0].Label == "北京" ? "北京（已更新）" : "北京");
        ToggleEnabled = new(() => Cities[2].IsEnabled = !Cities[2].IsEnabled);
        ChangeOptions = new(() => { if (Cities.Count == 6) Cities.Add(new("nanjing", "南京")); else Cities.RemoveAt(Cities.Count - 1); });
    }
    private void Changed(string name) { PropertyChanged?.Invoke(this, new(name)); PropertyChanged?.Invoke(this, new(nameof(Status))); }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class MultiSelectCity(string id, string label, bool enabled = true) : INotifyPropertyChanged
{
    public string Id { get; } = id;
    private string _label = label; private bool _enabled = enabled;
    public string Label { get => _label; set { if (_label == value) return; _label = value; PropertyChanged?.Invoke(this, new(nameof(Label))); } }
    public bool IsEnabled { get => _enabled; set { if (_enabled == value) return; _enabled = value; PropertyChanged?.Invoke(this, new(nameof(IsEnabled))); } }
    public override string ToString() => Label;
    public event PropertyChangedEventHandler? PropertyChanged;
}
