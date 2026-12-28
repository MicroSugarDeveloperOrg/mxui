using System.ComponentModel;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.RenderSample;
public sealed class RenderSampleAntDropdowns : DrawingStack
{
    public DropdownExampleModel Model { get; } = new();
    private readonly List<IDisposable> _triggers = new();
    public RenderSampleAntDropdowns()
    {
        Spacing = 8;
        Children.Add(new DrawingTextBlock { Text = "Dropdown：悬停 / 点击 / 右键；十二种定位、箭头、级联菜单和分离按钮。" });
        Children.Add(new DrawingTextBlock { Text = "键盘：聚焦触发器后 ↓ / ↑ 打开并定位首项 / 末项；Home / End 到两端，方向键跳过禁用项；Escape 逐层返回，Tab 离开菜单。组合按钮可用 F4 / Alt+↓。", Wrapping = TextLayoutWrapping.Wrap });
        var actions = new DrawingWrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        actions.Children.Add(CreateSplit("执行主命令"));
        var pinned = new DrawingToggleSplitButton { Content = "固定项目", DropDownFlyout = CreateMenu() };
        pinned.SetBinding(DrawingToggleSplitButton.IsCheckedProperty, new TypedBinding<DropdownExampleModel, bool>(Model,
            static model => model.IsPinned, nameof(DropdownExampleModel.IsPinned), BindingMode.TwoWay,
            static (model, value) => model.IsPinned = value));
        actions.Children.Add(pinned);
        actions.Children.Add(new DrawingButton { Content = "切换固定", Command = Model.TogglePinned });
        actions.Children.Add(new DrawingDropDownButton { Content = "单独下拉", Flyout = CreateMenu() });
        var disabledPrimary = CreateSplit("主命令禁用");
        disabledPrimary.Command = new Command(() => { }, () => false);
        actions.Children.Add(disabledPrimary);
        var disabledDropDown = CreateSplit("下拉禁用");
        disabledDropDown.IsDropDownEnabled = false;
        actions.Children.Add(disabledDropDown);
        Children.Add(actions);
        var row = new DrawingWrapPanel { ItemSpacing = 8, LineSpacing = 8 }; Children.Add(row);
        foreach (var (label, trigger) in new[] { ("悬停菜单", DrawingDropdownTrigger.Hover), ("点击菜单", DrawingDropdownTrigger.Click), ("右键菜单", DrawingDropdownTrigger.ContextMenu) })
        {
            var button = new DrawingButton { Content = label, Width = 120 }; var menu = CreateMenu(); row.Children.Add(button);
            _triggers.Add(menu.AttachTrigger(button, trigger));
        }
        var arrowMenu = CreateMenu(); DropdownAssist.SetShowArrow(arrowMenu, true); arrowMenu.MenuPlacement = DrawingDropdownPlacement.BottomRight; arrowMenu.PointAtCenter = true;
        row.Children.Add(new DrawingButton { Content = "右对齐与箭头", Width = 160, Flyout = arrowMenu });
        Children.Add(new DrawingTextBlock { Text = "组合按钮：主操作与菜单分别触发，拼接处保持直角，外侧保留圆角。" });
        var variants = new DrawingWrapPanel { ItemSpacing = 12, LineSpacing = 12 }; Children.Add(variants);
        foreach (var (label, classes) in new[] { ("Default", ""), ("Primary", "primary"), ("Danger", "primary error"), ("Dashed", "dashed"), ("Text", "text"), ("Link", "link") })
        {
            var split = CreateSplit(label); foreach (var style in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries)) split.StyleClasses.Add(style);
            variants.Children.Add(split);
        }
        var sizes = new DrawingWrapPanel { ItemSpacing = 12, LineSpacing = 12 }; Children.Add(sizes);
        foreach (var size in new[] { ButtonSize.Small, ButtonSize.Medium, ButtonSize.Large })
        { var split = CreateSplit(size.ToString()); ButtonAssist.SetSize(split, size); sizes.Children.Add(split); }
        var disabled = CreateSplit("Disabled"); disabled.IsEnabled = false; sizes.Children.Add(disabled);
        var custom = CreateSplit("自定义菜单图标"); SplitButtonAssist.SetIcon(custom, "↓"); sizes.Children.Add(custom);
        var loading = CreateSplit("MVVM 加载"); loading.StyleClasses.Add("primary");
        loading.SetBinding(DrawingButton.IsLoadingProperty, new TypedBinding<DropdownExampleModel, bool>(Model, m => m.IsLoading, nameof(DropdownExampleModel.IsLoading)));
        sizes.Children.Add(loading);
        Children.Add(new DrawingButton { Content = "切换加载状态", Command = Model.ToggleLoading });
        var rtl = new DrawingStack { Orientation = Orientation.Horizontal, FlowDirection = DrawingFlowDirection.RightToLeft, HorizontalAlignment = HorizontalAlignment.Left };
        rtl.Children.Add(CreateSplit("RTL 组合按钮")); Children.Add(rtl);
        var status = new DrawingTextBlock(); status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<DropdownExampleModel, string>(Model, m => m.Status, nameof(DropdownExampleModel.Status))); Children.Add(status);
    }
    private DrawingSplitButton CreateSplit(string label) => new() { Content = label, DropDownFlyout = CreateMenu(), Command = Model.Invoke, CommandParameter = label };
    private DrawingMenuFlyout CreateMenu()
    {
        var menu = new DrawingMenuFlyout();
        menu.Items.Add(new DrawingMenuItem { Header = "新建", Command = Model.Invoke, CommandParameter = "新建" });
        var group = new DrawingMenuItem { Header = "导出格式", IsGroupHeader = true };
        group.Items.Add(new DrawingMenuItem { Header = "PDF", Command = Model.Invoke, CommandParameter = "PDF" }); group.Items.Add(new DrawingMenuItem { Header = "图片", Command = Model.Invoke, CommandParameter = "图片" }); menu.Items.Add(group);
        var nested = new DrawingMenuItem { Header = "更多操作" }; nested.Items.Add(new DrawingMenuItem { Header = "共享", Command = Model.Invoke, CommandParameter = "共享" }); nested.Items.Add(new DrawingMenuItem { Header = "复制链接", Command = Model.Invoke, CommandParameter = "复制链接" }); menu.Items.Add(nested);
        menu.Items.Add(new DrawingMenuItem { Header = "不可用操作", IsEnabled = false });
        var danger = new DrawingMenuItem { Header = "删除", Command = Model.Invoke, CommandParameter = "删除" }; MenuAssist.SetIsDanger(danger, true); menu.Items.Add(danger); return menu;
    }
}

public sealed class DropdownExampleModel : INotifyPropertyChanged
{
    private string _status = "选择下拉菜单操作，或点击 SplitButton 主按钮。";
    public string Status { get => _status; private set { _status = value; PropertyChanged?.Invoke(this, new(nameof(Status))); } }
    public Command<string?> Invoke { get; }
    private bool _isLoading;
    public bool IsLoading { get => _isLoading; set { _isLoading = value; PropertyChanged?.Invoke(this, new(nameof(IsLoading))); } }
    public Command ToggleLoading { get; }
    public Command TogglePinned { get; }
    private bool _isPinned;
    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (_isPinned == value) return;
            _isPinned = value;
            PropertyChanged?.Invoke(this, new(nameof(IsPinned)));
            Status = value ? "Pinned: yes" : "Pinned: no";
        }
    }
    public DropdownExampleModel()
    {
        Invoke = new(value => Status = "Executed: " + value);
        ToggleLoading = new(() => IsLoading = !IsLoading);
        TogglePinned = new(() => IsPinned = !IsPinned);
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
