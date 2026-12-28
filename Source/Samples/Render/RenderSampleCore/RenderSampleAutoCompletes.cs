using System.ComponentModel;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleAutoCompletes : DrawingStack
{
    public AutoCompleteExampleModel Model { get; } = new();
    public DrawingAutoCompleteBox Local { get; }
    public DrawingAutoCompleteBox Remote { get; }
    public RenderSampleAutoCompletes()
    {
        Spacing = 12;
        Children.Add(new DrawingTextBlock { Text = "AutoCompleteBox · 文本、选中项、异步建议与焦点", FontSize = 20 });
        Local = new() { AutomationName = "本地自动补全", Width = 420, ItemsSource = Model.Cities,
            TextSelector = static item => ((AutoCompleteCity)item!).Name,
            ItemEnabledSelector = static item => item is not AutoCompleteCity { Enabled: false }, PlaceholderText = "输入 A；方向键跳过禁用建议" };
        Local.SetBinding(DrawingComboBox.TextProperty, new TypedBinding<AutoCompleteExampleModel, string>(Model, static m => m.LocalText, nameof(Model.LocalText), BindingMode.TwoWay, static (m, v) => m.LocalText = v));
        Local.SetBinding(DrawingListBox.SelectedItemProperty, new TypedBinding<AutoCompleteExampleModel, object?>(Model, static m => m.LocalChoice, nameof(Model.LocalChoice), BindingMode.TwoWay, static (m, v) => m.LocalChoice = v));
        Children.Add(Local);
        Remote = new() { AutomationName = "异步自动补全", Width = 420, AsyncPopulator = Model.SearchAsync,
            TextSelector = static item => ((AutoCompleteCity)item!).Name, PlaceholderText = "异步查询：Al / empty / error", SearchDelay = 80 };
        SelectAssist.SetAllowClear(Remote, true);
        Remote.SetBinding(DrawingComboBox.TextProperty, new TypedBinding<AutoCompleteExampleModel, string>(Model, static m => m.Query, nameof(Model.Query), BindingMode.TwoWay, static (m, v) => m.Query = v));
        Remote.SetBinding(DrawingComboBox.SelectedSuggestionProperty, new TypedBinding<AutoCompleteExampleModel, object?>(Model, static m => m.Choice, nameof(Model.Choice), BindingMode.TwoWay, static (m, v) => m.Choice = v));
        Remote.SetBinding(DrawingControl.IsEnabledProperty, new TypedBinding<AutoCompleteExampleModel, bool>(Model, static m => m.Enabled, nameof(Model.Enabled)));
        Remote.SetBinding(DrawingComboBox.IsDropDownOpenProperty, new TypedBinding<AutoCompleteExampleModel, bool>(Model, static m => m.Open, nameof(Model.Open), BindingMode.TwoWay, static (m, v) => m.Open = v));
        Children.Add(Remote);
        var state = new DrawingTextBlock(); state.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<DrawingComboBox, string>(Remote, static b => "IsSearching=" + b.IsSearching, nameof(Remote.IsSearching))); Children.Add(state);
        var error = new DrawingTextBlock(); error.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<DrawingComboBox, string>(Remote, static b => "SearchError=" + b.SearchError, nameof(Remote.SearchError))); Children.Add(error);
        var actions = new DrawingSpace { Spacing = 10, Wrap = true };
        actions.Children.Add(new DrawingButton { Width = 140, Content = "VM 设置文本", Command = Model.SetText });
        actions.Children.Add(new DrawingButton { Width = 140, Content = "VM 设置建议", Command = Model.SetChoice });
        actions.Children.Add(new DrawingButton { Width = 140, Content = "快速切换查询", Command = Model.Race });
        actions.Children.Add(new DrawingButton { Width = 140, Content = "禁用 / 启用补全", Command = Model.ToggleEnabled }); Children.Add(actions);
        var status = new DrawingTextBlock { Wrapping = TextLayoutWrapping.Wrap };
        status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<AutoCompleteExampleModel, string>(Model, static m => m.Status, nameof(Model.Status))); Children.Add(status);
        Children.Add(new DrawingAutoCompleteBox { AutomationName = "行内补全", Width = 420, ItemsSource = new[] { "Alpine", "Alpha", "Beta" }, IsTextCompletionEnabled = true, PlaceholderText = "输入 Alp，补齐部分保持选中" });
        Children.Add(new DrawingAutoCompleteBox { AutomationName = "下拉按钮自动补全", Width = 420, ShowDropDownButton = true, MaxSuggestionCount = 5,
            ItemsSource = new[] { "Amsterdam", "Ankara", "Athens", "Berlin", "Bern", "Brussels", "Budapest", "Copenhagen" }, PlaceholderText = "箭头列出全部（最多 5 条）；输入 B 只列匹配项" });
        Children.Add(new DrawingAutoCompleteBox { AutomationName = "禁用自动补全", Width = 420, IsEnabled = false, Text = "Disabled", ItemsSource = new[] { "Disabled" } });
    }
}

public sealed record AutoCompleteCity(string Name, bool Enabled = true);
public sealed class AutoCompleteExampleModel : INotifyPropertyChanged
{
    public AutoCompleteCity[] Cities { get; } = [new("Alpha"), new("Albatross（禁用）", false), new("Alpine"), new("Beta")];
    private string _localText = "", _query = "";
    private object? _localChoice, _choice; private bool _enabled = true, _open;
    public string LocalText { get => _localText; set { if (_localText == value) return; _localText = value; Changed(nameof(LocalText)); } }
    public object? LocalChoice { get => _localChoice; set { if (ReferenceEquals(_localChoice, value)) return; _localChoice = value; Changed(nameof(LocalChoice)); } }
    public string Query { get => _query; set { if (_query == value) return; _query = value; Changed(nameof(Query)); } }
    public object? Choice { get => _choice; set { if (ReferenceEquals(_choice, value)) return; _choice = value; Changed(nameof(Choice)); } }
    public bool Enabled { get => _enabled; set { _enabled = value; Changed(nameof(Enabled)); } }
    public bool Open { get => _open; set { _open = value; Changed(nameof(Open)); } }
    public string Status => $"Local.Text={LocalText} · SelectedItem={(LocalChoice as AutoCompleteCity)?.Name ?? "null"}\nRemote.Text={Query} · SelectedSuggestion={(Choice as AutoCompleteCity)?.Name ?? "null"} · Popup={Open} · Enabled={Enabled}";
    public Command SetText { get; }
    public Command SetChoice { get; }
    public Command Race { get; }
    public Command ToggleEnabled { get; }
    public AutoCompleteExampleModel()
    {
        SetText = new(() => Query = "Al"); SetChoice = new(() => Choice = new AutoCompleteCity("Remote choice"));
        Race = new(() => { Query = "slow"; Query = "Al"; }); ToggleEnabled = new(() => Enabled = !Enabled);
    }
    public async Task<IEnumerable<object>> SearchAsync(string? query, CancellationToken token)
    {
        await Task.Delay(query == "slow" ? 1200 : 240, token);
        if (query == "error") throw new InvalidOperationException("示例查询失败；修改文字可重试");
        if (query == "empty") return [];
        return new[] { "Alpha remote", "Alpine remote", "Beta remote" }.Where(name => name.Contains(query ?? "", StringComparison.OrdinalIgnoreCase)).Select(name => (object)new AutoCompleteCity(name)).ToArray();
    }
    private void Changed(string name) { PropertyChanged?.Invoke(this, new(name)); PropertyChanged?.Invoke(this, new(nameof(Status))); }
    public event PropertyChangedEventHandler? PropertyChanged;
}
