using System.ComponentModel;
using MicroSugar.Mxui.Rendering;
using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
namespace MicroSugar.Mxui.RenderSample;
/// <summary>Ant navigation over the same Menu contract used by desktop command menus.</summary>
public sealed class RenderSampleAntMenus : DrawingStack
{
    public AntMenuModel Model { get; } = new();
    public DrawingMenu InlineMenu { get; } = null!;
    public RenderSampleAntMenus()
    {
        Spacing = 12;
        Children.Add(new DrawingTextBlock { Text = "Menu 导航：横向 / 纵向弹出 / 内嵌展开与收起；共享普通 VM 的 SelectedKey。", Wrapping = TextLayoutWrapping.Wrap });
        foreach (var mode in new[] { DrawingMenuMode.Horizontal, DrawingMenuMode.Vertical, DrawingMenuMode.Inline })
        {
            var menu = new DrawingMenu { Mode = mode, IsNavigationEnabled = true, ItemsSource = Model.Nodes, HorizontalAlignment = HorizontalAlignment.Left };
            menu.ItemTemplate = new DrawingDataTemplate(node => Create((AntMenuNode)node!), typeof(AntMenuNode));
            menu.SetBinding(DrawingMenu.SelectedKeyProperty, new TypedBinding<AntMenuModel, object?>(Model, m => m.SelectedKey, nameof(AntMenuModel.SelectedKey), BindingMode.TwoWay, (m, v) => m.SelectedKey = v));
            if (mode != DrawingMenuMode.Horizontal) menu.Width = 256; else menu.Width = 360;
            if (mode == DrawingMenuMode.Inline)
            {
                InlineMenu = menu;
                menu.SetBinding(DrawingMenu.IsInlineCollapsedProperty, new TypedBinding<AntMenuModel, bool>(Model, m => m.Collapsed, nameof(AntMenuModel.Collapsed), BindingMode.TwoWay, (m, v) => m.Collapsed = v));
                menu.SetBinding(DrawingElement.WidthProperty, new TypedBinding<AntMenuModel, double>(Model, m => m.Collapsed ? 80 : 256, nameof(AntMenuModel.Collapsed)));
            }
            Children.Add(menu);
        }
        Children.Add(new DrawingTextBlock { Text = "Light / Dark 独立配色；Dark 选中项为主题色填充、白色文字。下方两个菜单共享选择和图标收缩状态。" });
        var schemes = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 16 };
        foreach (var scheme in new[] { MenuColorScheme.Light, MenuColorScheme.Dark })
        {
            var variant = new DrawingMenu { Mode = DrawingMenuMode.Inline, IsNavigationEnabled = true, ItemsSource = Model.Nodes,
                ItemTemplate = new DrawingDataTemplate(node => Create((AntMenuNode)node!), typeof(AntMenuNode)), VerticalAlignment = VerticalAlignment.Top };
            MenuAssist.SetColorScheme(variant, scheme);
            variant.SetBinding(DrawingMenu.SelectedKeyProperty, new TypedBinding<AntMenuModel, object?>(Model, m => m.SelectedKey, nameof(AntMenuModel.SelectedKey), BindingMode.TwoWay, (m, v) => m.SelectedKey = v));
            variant.SetBinding(DrawingMenu.IsInlineCollapsedProperty, new TypedBinding<AntMenuModel, bool>(Model, m => m.Collapsed, nameof(AntMenuModel.Collapsed), BindingMode.TwoWay, (m, v) => m.Collapsed = v));
            variant.SetBinding(DrawingElement.WidthProperty, new TypedBinding<AntMenuModel, double>(Model, m => m.Collapsed ? 80 : 256, nameof(AntMenuModel.Collapsed)));
            schemes.Children.Add(variant);
        }
        Children.Add(schemes);
        Children.Add(new DrawingTextBlock { Text = "侧向菜单：以下菜单优先向左弹出；接近视口边界时自动调整。" });
        var left = new DrawingMenu { Mode = DrawingMenuMode.Vertical, SubMenuPlacement = PopupPlacement.Left, IsNavigationEnabled = true, Width = 256, ItemsSource = Model.Nodes, ItemTemplate = new DrawingDataTemplate(node => Create((AntMenuNode)node!)), HorizontalAlignment = HorizontalAlignment.Right };
        Children.Add(left);
        Children.Add(new DrawingButton { Content = "内嵌菜单收起 / 展开", Command = Model.Toggle });
        Children.Add(new DrawingButton { Content = "从 VM 选中分析页面", Command = Model.Select });
        Children.Add(new DrawingButton { Content = "更新普通模型与子项集合", Command = Model.Update });
        var status = new DrawingTextBlock(); status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<AntMenuModel, string>(Model, m => $"SelectedKey={m.SelectedKey}", nameof(AntMenuModel.SelectedKey))); Children.Add(status);
    }
    private static DrawingMenuItem Create(AntMenuNode node)
    {
        var item = new DrawingMenuItem { IsGroupHeader = node.IsGroup, Key = node.Key, Icon = node.Icon, ItemsSource = node.Children, Command = node.Command, IsExpanded = true };
        item.ItemTemplate = new DrawingDataTemplate(child => Create((AntMenuNode)child!), typeof(AntMenuNode));
        item.SetBinding(DrawingContentControl.ContentProperty, new TypedBinding<AntMenuNode, object?>(node, n => n.Title, nameof(AntMenuNode.Title)));
        if (node.Key == "danger") MenuAssist.SetIsDanger(item, true);
        return item;
    }
}
public sealed class AntMenuNode(string key, string title, string icon, Command? command = null, bool isGroup = false) : INotifyPropertyChanged
{
    private string _title = title;
    public bool IsGroup { get; } = isGroup;
    public string Key { get; } = key;
    public string Icon { get; } = icon;
    public Command? Command { get; } = command;
    public string Title { get => _title; set { _title = value; PropertyChanged?.Invoke(this, new(nameof(Title))); } }
    public ObservableCollection<AntMenuNode> Children { get; } = new();
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed class AntMenuModel : INotifyPropertyChanged
{
    private object? _selected = "home"; private bool _collapsed; private int _revision;
    public object? SelectedKey { get => _selected; set { _selected = value; PropertyChanged?.Invoke(this, new(nameof(SelectedKey))); } }
    public bool Collapsed { get => _collapsed; set { _collapsed = value; PropertyChanged?.Invoke(this, new(nameof(Collapsed))); } }
    public ObservableCollection<AntMenuNode> Nodes { get; } = new();
    public Command Toggle { get; } public Command Select { get; } public Command Update { get; }
    public AntMenuModel()
    {
        Nodes.Add(new("home", "首页", "⌂", new Command(() => SelectedKey = "home")));
        var pages = new AntMenuNode("pages", "工作空间", "▣"); pages.Children.Add(new("analysis", "数据分析", "◷", new Command(() => SelectedKey = "analysis"))); pages.Children.Add(new("reports", "报告", "≡")); Nodes.Add(pages);
        var group = new AntMenuNode("group", "分组标题（不可点击，子项直接可见）", "", isGroup: true);
        group.Children.Add(new("settings", "设置", "⚙")); group.Children.Add(new("members", "成员", "+")); pages.Children.Add(group);
        Nodes.Add(new("disabled", "无权限", "×", new Command(() => { }, () => false)));
        Nodes.Add(new("danger", "删除记录", "!"));
        Toggle = new(() => Collapsed = !Collapsed); Select = new(() => SelectedKey = "analysis");
        Update = new(() => { Nodes[1].Title = "工作空间 " + ++_revision; if ((_revision & 1) != 0) pages.Children.Add(new("dynamic", "动态子项", "+")); else pages.Children.RemoveAt(pages.Children.Count - 1); });
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
