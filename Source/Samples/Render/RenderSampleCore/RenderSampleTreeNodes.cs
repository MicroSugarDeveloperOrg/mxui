using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleTreeNodes : DrawingStack
{
    public TreeNodesModel Model { get; } = new();
    public DrawingTreeView Tree { get; }
    public RenderSampleTreeNodes()
    {
        Spacing = 12;
        Children.Add(new DrawingTextBlock { Text = "TreeView：点击 +/− 展开折叠；方向键、Home / End、PageUp / PageDown 导航。" });
        var actions = new DrawingSpace { Spacing = 12, Wrap = true };
        actions.Children.Add(new DrawingButton { Content = "VM 选择工程", Width = 150, Command = Model.SelectRoot });
        actions.Children.Add(new DrawingButton { Content = "VM 选择末项", Width = 150, Command = Model.SelectLast });
        actions.Children.Add(new DrawingButton { Content = "启用 / 禁用树", Width = 150, Command = Model.ToggleEnabled });
        actions.Children.Add(new DrawingButton { Content = "启用 / 禁用 Core", Width = 170, Command = Model.ToggleCore }); Children.Add(actions);
        Children.Add(new DrawingTextBlock { Text = "展开“2000项”后从 VM 选择末项可自动滚动揭示；折叠保留逻辑选择，禁用分支的后代也禁用。" });
        Tree = new DrawingTreeView { AutomationName = "工程树", Height = 320, ItemsSource = Model.Roots,
            ItemEnabledSelector = static item => ((TreeNodeModel)item!).Enabled,
            SemanticItemNameSelector = static item => ((TreeNodeModel)item!).Label,
            ItemTemplate = new DrawingTreeDataTemplate(static item =>
            {
                var label = new DrawingTextBlock();
                label.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<TreeNodeModel, string>((TreeNodeModel)item!,
                    static node => node.Label, nameof(TreeNodeModel.Label))); return label;
            }, static item => ((TreeNodeModel)item!).Children, typeof(TreeNodeModel), [nameof(TreeNodeModel.Children)]) };
        Tree.SetBinding(DrawingTreeView.SelectedItemProperty, new TypedBinding<TreeNodesModel, object?>(Model,
            static model => model.Selected, nameof(TreeNodesModel.Selected), BindingMode.TwoWay, static (model, item) => model.Selected = item));
        Tree.SetBinding(DrawingControl.IsEnabledProperty, new TypedBinding<TreeNodesModel, bool>(Model,
            static model => model.Enabled, nameof(TreeNodesModel.Enabled)));
        Tree.SetIsExpanded(Model.Root, true); Children.Add(Tree);
        var edits = new DrawingSpace { Spacing = 12, Wrap = true };
        edits.Children.Add(new DrawingButton { Content = "添加节点", Width = 140, Command = Model.Add });
        edits.Children.Add(new DrawingButton { Content = "移除新增节点", Width = 160, Command = Model.Remove });
        edits.Children.Add(new DrawingButton { Content = "重命名工程", Width = 150, Command = Model.Rename }); Children.Add(edits);
        AddLongRangeActions();
        var status = new DrawingTextBlock(); status.SetBinding(DrawingTextBlock.TextProperty,
            new TypedBinding<TreeNodesModel, string>(Model, static model => model.Status, nameof(TreeNodesModel.Status))); Children.Add(status);
    }

    private void AddLongRangeActions()
    {
        TreeNodeModel? branch = null;
        var actions = new DrawingSpace { Spacing = 12, Wrap = true };
        var status = new DrawingTextBlock { IsVisible = false };
        void Add(string text, Action action) =>
            actions.Children.Add(new DrawingButton { Content = text, Command = new Command(action) });
        DrawingScrollViewer? Scroll() =>
            Tree.TemplateNameScope?.Find<DrawingTreeViewPresenter>("PART_ItemsPresenter")?.Scroll as DrawingScrollViewer;

        Add("载入长程分支", () =>
        {
            if (branch is not null) return;
            branch = new TreeNodeModel("长程分支",
                Enumerable.Range(1, 40_000).Select(index => new TreeNodeModel($"长程节点 {index}")));
            Model.Roots.Insert(Model.Roots.Count - 1, branch);
        });
        Add("定位树长程", () => Scroll()?.ScrollTo(749_700.25));
        Add("VM 选择长程末项", () =>
        {
            if (branch is not null) Model.Selected = branch.Children[^1];
        });
        Add("折叠长程分支", () =>
        {
            if (branch is not null) Tree.SetIsExpanded(branch, false);
        });
        Add("移除长程分支", () =>
        {
            if (branch is null) return;
            Model.Roots.Remove(branch);
            branch = null;
        });
        Add("读取树实现窗口", () =>
        {
            if (Scroll() is not { Items: { } items } scroll) return;
            status.Text = FormattableString.Invariant(
                $"树偏移 Y={scroll.VerticalOffset:0.##} · 总长={scroll.ExtentHeight:0.##} · 可见序列={Tree.VisibleItemCount} · 实现={items.ItemContainers.Count}");
            status.IsVisible = true;
        });
        Children.Add(actions);
        Children.Add(status);
    }
}
public sealed class TreeNodesModel : INotifyPropertyChanged
{
    public TreeNodeModel Root { get; } = new("工程");
    public TreeNodeModel Core { get; } = new("Core");
    public TreeNodeModel Large { get; } = new("2000项");
    public ObservableCollection<TreeNodeModel> Roots { get; } = new();
    private object? _selected; private bool _enabled = true; private int _next;
    public object? Selected { get => _selected; set { if (ReferenceEquals(_selected, value)) return; _selected = value; Changed(nameof(Selected)); } }
    public bool Enabled => _enabled;
    public string Status => $"VM.Selected={(Selected as TreeNodeModel)?.Label ?? "none"} · Enabled={Enabled} · Core.Enabled={Core.Enabled} · RootChildren={Root.Children.Count}";
    public Command SelectRoot { get; }
    public Command SelectLast { get; }
    public Command ToggleEnabled { get; }
    public Command ToggleCore { get; }
    public Command Add { get; }
    public Command Remove { get; }
    public Command Rename { get; }
    public TreeNodesModel()
    {
        Root.Children.Add(new("禁用节点") { Enabled = false }); Core.Children.Add(new("Render")); Core.Children.Add(new("Input")); Root.Children.Add(Core);
        for (var i = 1; i <= 2000; i++) Large.Children.Add(new($"Item {i:0000}")); Root.Children.Add(Large);
        Roots.Add(Root); var docs = new TreeNodeModel("文档"); docs.Children.Add(new("README")); Roots.Add(docs); _selected = Root;
        SelectRoot = new(() => Selected = Root); SelectLast = new(() => Selected = Large.Children[^1]);
        ToggleEnabled = new(() => { _enabled = !_enabled; Changed(nameof(Enabled)); });
        ToggleCore = new(() => { Core.Enabled = !Core.Enabled; Changed(nameof(Status)); });
        Remove = new(RemoveLast, () => Root.Children.Count > 3);
        Add = new(() => { Root.Children.Add(new("动态节点 " + ++_next)); Remove.RaiseCanExecuteChanged(); Changed(nameof(Status)); });
        Rename = new(() => { Root.Label = Root.Label == "工程" ? "工程（已更新）" : "工程"; Changed(nameof(Status)); });
    }
    private void RemoveLast() { Root.Children.RemoveAt(Root.Children.Count - 1); Remove.RaiseCanExecuteChanged(); Changed(nameof(Status)); }
    private void Changed(string name) { PropertyChanged?.Invoke(this, new(name)); if (name != nameof(Status)) PropertyChanged?.Invoke(this, new(nameof(Status))); }
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed class TreeNodeModel(string label) : INotifyPropertyChanged
{
    public TreeNodeModel(string label, IEnumerable<TreeNodeModel> children) : this(label)
        => Children = new(children);

    private string _label = label; private bool _enabled = true;
    public string Label { get => _label; set { if (_label == value) return; _label = value; PropertyChanged?.Invoke(this, new(nameof(Label))); } }
    public bool Enabled { get => _enabled; set { if (_enabled == value) return; _enabled = value; PropertyChanged?.Invoke(this, new(nameof(Enabled))); } }
    public ObservableCollection<TreeNodeModel> Children { get; } = new();
    public event PropertyChangedEventHandler? PropertyChanged;
}
