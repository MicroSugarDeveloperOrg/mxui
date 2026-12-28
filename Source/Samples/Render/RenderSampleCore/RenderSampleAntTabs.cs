using MicroSugar.Mxui.Input;
using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.RenderSample;
public sealed class RenderSampleAntTabs : DrawingStack
{
    public AntTabsModel Model { get; } = new();
    public DrawingTabControl Tabs { get; }
    public RenderSampleAntTabs()
    {
        Spacing = 8;
        Tabs = new DrawingTabControl { Height = 180, AutomationName = "业务页签", ItemsSource = Model.Pages, IsTabCloseEnabled = true, ItemEnabledSelector = value => value is AntTabPage { IsEnabled: true }, SemanticItemNameSelector = value => (value as AntTabPage)?.Title };
        Tabs.HeaderTemplate = new DrawingDataTemplate(value => { var page = (AntTabPage)value!; var label = new DrawingTextBlock(); label.SetBinding(DrawingTextBlock.ForegroundProperty, new DrawingSourceBinding(DrawingSourceReference.Ancestor<DrawingTabHeader>(), element => ((DrawingTabHeader)element).Foreground, nameof(DrawingTabHeader.Foreground))); label.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<AntTabPage, string>(page, p => p.Title, nameof(AntTabPage.Title))); return label; });
        Tabs.ContentTemplate = new DrawingDataTemplate(value => { var page = (AntTabPage)value!; var editor = new DrawingTextBox { Placeholder = "业务文本存储在 VM，切换页面后仍保留" }; editor.SetBinding(DrawingTextBox.TextProperty, new TypedBinding<AntTabPage, string>(page, p => p.Text, nameof(AntTabPage.Text), BindingMode.TwoWay, (p, v) => p.Text = v)); return editor; });
        Tabs.SetBinding(DrawingListBox.SelectedIndexProperty, new TypedBinding<AntTabsModel, int>(Model, m => m.SelectedIndex, nameof(AntTabsModel.SelectedIndex), BindingMode.TwoWay, (m, v) => m.SelectedIndex = v));
        Tabs.SetBinding(DrawingControl.IsEnabledProperty, new TypedBinding<AntTabsModel, bool>(Model, m => m.Enabled, nameof(AntTabsModel.Enabled)));
        var placement = new DrawingComboBox { Width = 240, ItemsSource = new[] { Dock.Top, Dock.Left, Dock.Right, Dock.Bottom } };
        placement.SetBinding(DrawingListBox.SelectedItemProperty, new TypedBinding<AntTabsModel, object?>(Model, m => m.Placement, nameof(AntTabsModel.Placement), BindingMode.TwoWay, (m, value) => { if (value is Dock dock) m.Placement = dock; }));
        Tabs.SetBinding(DrawingTabControl.TabStripPlacementProperty, new TypedBinding<AntTabsModel, Dock>(Model, m => m.Placement, nameof(AntTabsModel.Placement), BindingMode.TwoWay, (m, value) => m.Placement = value));
        Children.Add(new DrawingTextBlock { Text = "页签方位：Top / Bottom 横向；Left / Right 纵向。" });
        Children.Add(new DrawingTextBlock { Text = "页签头：横向用左右键，纵向用上下键，Home / End 定位两端；Ctrl+Tab / Ctrl+Shift+Tab 切页，Ctrl+W 关闭。Tab 从选中页签进入内容区；关闭或从 VM 移除当前页后自动恢复焦点。", Wrapping = TextLayoutWrapping.Wrap });
        Children.Add(placement); Children.Add(Tabs);
        Children.Add(new DrawingTabStrip
        {
            AutomationName = "独立页签", Height = 44,
            ItemsSource = new[] { "摘要", "无权限页签", "报表" },
            ItemEnabledSelector = static item => !Equals(item, "无权限页签")
        });
        var status = new DrawingTextBlock(); status.SetBinding(DrawingTextBlock.TextProperty,
            new TypedBinding<AntTabsModel, string>(Model, model => model.Status, nameof(AntTabsModel.Status))); Children.Add(status);
        Children.Add(new DrawingButton { Content = "从 VM 切换页面", Command = new Command(() =>
        {
            var enabled = Enumerable.Range(0, Model.Pages.Count).Where(index => Model.Pages[index].IsEnabled).ToArray();
            if (enabled.Length > 0) Model.SelectedIndex = enabled[(Array.IndexOf(enabled, Model.SelectedIndex) + 1) % enabled.Length];
        }) });
        Children.Add(new DrawingButton { Content = "从 VM 移除当前页", Command = new Command(() => { if (Model.SelectedIndex >= 0 && Model.SelectedIndex < Model.Pages.Count) Model.Pages.RemoveAt(Model.SelectedIndex); }) });
        Children.Add(new DrawingButton { Content = "添加页签", Command = new Command(() => Model.Pages.Add(new AntTabPage("新增页 " + (Model.Pages.Count + 1)))) });
        Children.Add(new DrawingButton { Content = "启用 / 禁用页签", Command = new Command(() => Model.Enabled = !Model.Enabled) });
        Children.Add(new DrawingButton { Content = "移动当前页到末尾", Command = new Command(() =>
        { if (Model.SelectedIndex >= 0 && Model.SelectedIndex < Model.Pages.Count) Model.Pages.Move(Model.SelectedIndex, Model.Pages.Count - 1); }) });
        Children.Add(new DrawingButton { Content = "更新标题 / 禁用状态", Command = new Command(() =>
        {
            if (Model.Pages.Count > 1) Model.Pages[1].Title = Model.Pages[1].Title == "项目" ? "正在进行的项目" : "项目";
            if (Model.Pages.Count > 2) Model.Pages[2].IsEnabled = !Model.Pages[2].IsEnabled;
        }) });
    }
}
public sealed class AntTabsModel : INotifyPropertyChanged
{
    public AntTabsModel() => Pages.CollectionChanged += (_, _) => PropertyChanged?.Invoke(this, new(nameof(Status)));
    private Dock _placement = Dock.Top;
    public Dock Placement { get => _placement; set { if (_placement == value) return; _placement = value; PropertyChanged?.Invoke(this, new(nameof(Placement))); } }
    private int _selected;
    public int SelectedIndex { get => _selected; set { if (_selected == value) return; _selected = value; PropertyChanged?.Invoke(this, new(nameof(SelectedIndex))); PropertyChanged?.Invoke(this, new(nameof(Status))); } }
    private bool _enabled = true;
    public bool Enabled { get => _enabled; set { if (_enabled == value) return; _enabled = value; PropertyChanged?.Invoke(this, new(nameof(Enabled))); PropertyChanged?.Invoke(this, new(nameof(Status))); } }
    public string Status => $"ViewModel.SelectedIndex={SelectedIndex}；Count={Pages.Count}；Enabled={Enabled}";
    public ObservableCollection<AntTabPage> Pages { get; } = new() { new("概览"), new("项目"), new("无权限", false) };
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed class AntTabPage(string title, bool enabled = true) : INotifyPropertyChanged
{
    private string _title = title, _text = ""; private bool _enabled = enabled;
    public string Title { get => _title; set { if (_title == value) return; _title = value; PropertyChanged?.Invoke(this, new(nameof(Title))); } }
    public string Text { get => _text; set { if (_text == value) return; _text = value; PropertyChanged?.Invoke(this, new(nameof(Text))); } }
    public bool IsEnabled { get => _enabled; set { if (_enabled == value) return; _enabled = value; PropertyChanged?.Invoke(this, new(nameof(IsEnabled))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}
