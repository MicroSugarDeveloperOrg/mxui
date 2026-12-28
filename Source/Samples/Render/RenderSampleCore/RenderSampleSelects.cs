using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleSelects : DrawingStack
{
    public SelectExampleModel Model { get; } = new();
    public DrawingComboBox Main { get; }
    public DrawingComboBox Search { get; }
    public DrawingComboBox BigData { get; }
    public RenderSampleSelects()
    {
        Spacing = 14; ClipToBounds = false; VerticalAlignment = VerticalAlignment.Top;
        Label("Select 选择器 · DrawingComboBox", 24);
        Label("单选 / 搜索 · Small 24 / Medium 32 / Large 40；支持键盘、触摸和 MVVM");
        AddLongCandidates();
        var small = Combo(260); SelectAssist.SetSize(small, InputSize.Small);
        var medium = Combo(260); var large = Combo(260); SelectAssist.SetSize(large, InputSize.Large); Row(small, medium, large);
        Label("Outlined / Filled / Borderless / Underlined");
        Row(new[] { InputVariant.Outlined, InputVariant.Filled, InputVariant.Borderless, InputVariant.Underlined }.Select(v => { var c = Combo(225); SelectAssist.SetVariant(c, v); return c; }).ToArray());
        Label("Error / Warning / Disabled / Loading");
        var error = Combo(225); SelectAssist.SetStatus(error, InputStatus.Error); var warning = Combo(225); SelectAssist.SetStatus(warning, InputStatus.Warning);
        var disabled = Combo(225); disabled.IsEnabled = false; var loading = Combo(225); SelectAssist.SetIsLoading(loading, true); Row(error, warning, disabled, loading);
        Label("MVVM · 普通模型、ObservableCollection、单项禁用、清除与显示标签更新");
        Main = Combo(360); SelectAssist.SetAllowClear(Main, true); SelectAssist.SetPrefix(Main, "城市");
        Main.SetBinding(DrawingListBox.SelectedItemProperty, new TypedBinding<SelectExampleModel, object?>(Model, static m => m.Selected, nameof(SelectExampleModel.Selected), BindingMode.TwoWay, static (m, v) => m.Selected = v as SelectCity));
        Main.SetBinding(DrawingComboBox.IsDropDownOpenProperty, new TypedBinding<SelectExampleModel, bool>(Model, static m => m.IsOpen, nameof(SelectExampleModel.IsOpen), BindingMode.TwoWay, static (m, v) => m.IsOpen = v));
        var suffix = Combo(320); SelectAssist.SetSuffix(suffix, "▼ 城市"); Row(Main, suffix);
        var actions = new DrawingSpace { Spacing = 12, Wrap = true, ClipToBounds = false };
        actions.Children.Add(new DrawingButton { Width = 140, Content = "切换下拉", Command = Model.Toggle }); actions.Children.Add(new DrawingButton { Width = 140, Content = "VM 赋值", Command = Model.Replace });
        actions.Children.Add(new DrawingButton { Width = 140, Content = "更新标签", Command = Model.Rename }); actions.Children.Add(new DrawingButton { Width = 140, Content = "新增选项", Command = Model.Add });
        actions.Children.Add(new DrawingButton { Width = 140, Content = "清除选择", Command = Main.ClearCommand }); Children.Add(actions);
        Label("搜索单选 · 搜索词与已选值分离；无结果保持下拉并显示空状态；自定义过滤支持拼音缩写");
        Search = Combo(420); Search.IsSearchEnabled = true; SelectAssist.SetAllowClear(Search, true);
        Search.OptionFilter = static (item, query) => item is SelectCity city && (city.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) || city.Code.Contains(query, StringComparison.OrdinalIgnoreCase));
        Search.SetBinding(DrawingComboBox.SearchTextProperty, new TypedBinding<SelectExampleModel, string>(Model, static m => m.Query, nameof(SelectExampleModel.Query), BindingMode.TwoWay, static (m, v) => m.Query = v));
        var free = new DrawingAutoCompleteBox { Width = 420, ItemsSource = new[] { "北京", "上海", "杭州" }, PlaceholderText = "AutoComplete：允许列表以外的自由文本" }; SelectAssist.SetAllowClear(free, true); Row(Search, free);
        Label("可编辑 ComboBox · Text 双向绑定；可提交候选或保留列表以外的文本");
        var editable = Combo(420); editable.IsEditable = true; editable.PlaceholderText = "可编辑 ComboBox：输入或选择城市";
        editable.SetBinding(DrawingComboBox.TextProperty, new TypedBinding<SelectExampleModel, string>(Model, static m => m.Draft,
            nameof(SelectExampleModel.Draft), BindingMode.TwoWay, static (m, value) => m.Draft = value));
        SelectAssist.SetAllowClear(editable, true); Children.Add(editable);
        Children.Add(new RenderSampleAutoCompletes());
        Label("虚拟化 5,000 项 / 空选项 / 上方末端对齐下拉");
        BigData = new DrawingComboBox { Width = 330, ItemsSource = Enumerable.Range(1, 5000).Select(i => "选项 " + i).ToArray(), PlaceholderText = "5,000 项虚拟化列表" };
        var empty = new DrawingComboBox { Width = 260, PlaceholderText = "空选项", EmptyContent = "没有可选城市" };
        var top = Combo(300); top.DropDownPlacement = SelectPopupPlacement.TopEnd; Row(BigData, empty, top);
        Label("方向键移动候选；Enter 提交；Esc 保留原选择并关闭。动效随统一开关 / 减少动态效果设置生效。");
        var status = new DrawingTextBlock { Wrapping = TextLayoutWrapping.Wrap }; status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<SelectExampleModel, string>(Model, static m => m.Status, nameof(SelectExampleModel.Status))); Children.Add(status);
    }
    private void AddLongCandidates()
    {
        var select = new DrawingComboBox { AutomationName = "长程单选", Width = 220, ItemExtent = 40, PlaceholderText = "选择长程选项" };
        var multi = new DrawingMultiSelect { AutomationName = "长程多选", Width = 240, ItemExtent = 40, PlaceholderText = "筛选长程选项" };
        var remote = new DrawingAutoCompleteBox { AutomationName = "长程异步建议", Width = 240, ItemExtent = 40,
            AsyncPopulator = LongSuggestions, PlaceholderText = "输入 batch 或 one" };
        var actions = new DrawingSpace { Spacing = 12, Wrap = true };
        actions.Children.Add(new DrawingButton { Content = "载入四万候选", Command = new Command(() =>
        {
            var items = Enumerable.Range(1, 40_000).Select(i => $"长程选项 {i:D5}").ToArray();
            select.ItemsSource = items;
            select.SelectedIndex = items.Length - 1;
            multi.ItemsSource = items;
        }) });
        actions.Children.Add(select);
        actions.Children.Add(multi);
        actions.Children.Add(remote);
        Children.Add(actions);
    }

    private static async Task<IEnumerable<object>> LongSuggestions(string? query, CancellationToken token)
    {
        if (query is not ("batch" or "one")) return [];
        await Task.Delay(query == "batch" ? 250 : 80, token);
        return query == "one" ? ["唯一建议"] :
            Enumerable.Range(1, 40_000).Select(i => (object)$"异步建议 {i:D5}").ToArray();
    }

    private DrawingComboBox Combo(double width) => new() { Width = width, ItemsSource = Model.Options, TextSelector = static item => item is SelectCity city ? city.Name + " / " + city.Code : item?.ToString() ?? "", ItemEnabledSelector = static item => item is not SelectCity { IsEnabled: false }, PlaceholderText = "请选择城市" };
    private void Row(params DrawingComboBox[] controls) { var row = new DrawingSpace { Spacing = 20, Wrap = true, ClipToBounds = false }; foreach (var control in controls) row.Children.Add(control); Children.Add(row); }
    private void Label(string text, double size = 16) => Children.Add(new DrawingTextBlock { Text = text, FontSize = size, Wrapping = TextLayoutWrapping.Wrap });
}

public sealed class SelectCity(string name, string code, bool enabled = true) : INotifyPropertyChanged
{
    private string _name = name; private bool _enabled = enabled;
    public string Name { get => _name; set { if (_name == value) return; _name = value; PropertyChanged?.Invoke(this, new(nameof(Name))); } }
    public string Code { get; } = code;
    public bool IsEnabled { get => _enabled; set { if (_enabled == value) return; _enabled = value; PropertyChanged?.Invoke(this, new(nameof(IsEnabled))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed class SelectExampleModel : INotifyPropertyChanged
{
    public ObservableCollection<SelectCity> Options { get; } = new() { new("北京", "BJ"), new("上海（禁用）", "SH", false), new("广州", "GZ"), new("深圳", "SZ"), new("杭州", "HZ") };
    private SelectCity? _selected; private string _query = "", _draft = ""; private bool _open; private int _revision;
    public SelectCity? Selected { get => _selected; set { if (ReferenceEquals(_selected, value)) return; _selected = value; Changed(nameof(Selected)); } }
    public string Query { get => _query; set { if (_query == value) return; _query = value; Changed(nameof(Query)); } }
    public string Draft { get => _draft; set { if (_draft == value) return; _draft = value; Changed(nameof(Draft)); } }
    public bool IsOpen { get => _open; set { if (_open == value) return; _open = value; Changed(nameof(IsOpen)); } }
    public string Status => $"ViewModel.Selected={Selected?.Name ?? "null"}；SearchText={Query}；IsOpen={IsOpen}；Text={Draft}";
    public Command Toggle { get; }
    public Command Replace { get; }
    public Command Rename { get; }
    public Command Add { get; }
    public SelectExampleModel() { Toggle = new Command(() => IsOpen = !IsOpen); Replace = new Command(() => { Selected = Options[2]; Draft = "来自 ViewModel"; }); Rename = new Command(() => { if (Selected is not null) Selected.Name = "更新城市 " + ++_revision; }); Add = new Command(() => Options.Add(new("新增城市 " + ++_revision, "NEW"))); }
    private void Changed(string name) { PropertyChanged?.Invoke(this, new(name)); PropertyChanged?.Invoke(this, new(nameof(Status))); }
    public event PropertyChangedEventHandler? PropertyChanged;
}
