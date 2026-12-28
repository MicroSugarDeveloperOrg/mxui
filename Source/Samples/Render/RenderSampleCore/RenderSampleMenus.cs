using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Windows.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

public partial class RenderSampleMenus
{
    private readonly RenderSampleMenuModel _model = new();
    private DrawingMenuItem? _dynamic;
    private readonly DrawingContextMenu _longMenu = new();
    public RenderSampleMenus()
    {
        DataContext = _model; InitializeModule();
        var navigation = new RenderSampleAntMenus();
        MenuExamples.Children.Insert(1, navigation);
        ExportText.Click += (_, _) => _model.Status = "Export Text 已执行；整个菜单链已关闭。";
        ContextAction.Click += (_, _) => _model.Status = "Context action 已执行。";
        LightChoice.Click += (_, _) => RequestedThemeVariant = global::MicroSugar.Mxui.ThemeVariant.Light;
        DarkChoice.Click += (_, _) => RequestedThemeVariant = global::MicroSugar.Mxui.ThemeVariant.Dark;
        OpenContext.Click += (_, _) => ContextActions.Open(ContextAnchor);
        var header = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 6 };
        header.Children.Add(new DrawingTextBlock { Text = "行内设置", VerticalAlignment = VerticalAlignment.Center });
        header.Children.Add(new DrawingTextBox { AutomationName = "菜单行内输入", Width = 120, Height = 32 });
        header.Children.Add(new DrawingButton
        {
            Content = "应用行内设置", Height = 32, Command = new Command(() => _model.Status = "行内设置已应用。")
        });
        InlineMenuItem.Header = header;
        InlineMenuItem.Template = new DrawingControlTemplate(owner => new DrawingContentPresenter { Content = ((DrawingMenuItem)owner).Header },
            context => context.RegisterName("PART_ContentPresenter", context.Root));
        ChangeCommand.Click += (_, _) => _model.ToggleCommand();
        ChangeDataMenu.Click += (_, _) => _model.ChangeDataMenu();
        ChangeMenuItems.Click += (_, _) =>
        {
            if (_dynamic is null)
            {
                _dynamic = new DrawingMenuItem { Header = "Dynamic command" };
                _dynamic.Click += (_, _) => _model.Status = "动态项执行成功。";
                DynamicMenu.Items.Add(_dynamic); _model.Status = "已新增动态项，模板无需重建。";
            }
            else { DynamicMenu.Items.Remove(_dynamic); _dynamic = null; _model.Status = "已移除动态项。"; }
        };
        LogicalOnlyChildren.Add(_longMenu);
        OpenLongMenu.Click += (_, _) =>
        {
            // Do not build/theme forty unopened rows while navigating to the page.
            if (_longMenu.Items.Count == 0)
                for (var index = 1; index <= 40; index++)
                {
                    var item = new DrawingMenuItem { Header = "Action " + index };
                    item.Click += (_, _) => _model.Status = "长菜单执行：" + item.Header;
                    _longMenu.Items.Add(item);
                }
            _longMenu.Open(OpenLongMenu);
        };
    }
}
public sealed class RenderSampleMenuModel : INotifyPropertyChanged
{
    private bool _wrapText, _enabled = true;
    private string _status = "Ctrl+N 是快捷键；InputGesture 只显示提示。切换菜单和 ContextMenu 的勾选项验证双向绑定。";
    private readonly MenuCommand _command;
    public ObservableCollection<RenderSampleMenuNode> Nodes { get; } = new();
    private int _revision;
    public ICommand NewCommand => _command;
    public bool WrapText { get => _wrapText; set { if (_wrapText == value) return; _wrapText = value; Changed(nameof(WrapText)); Status = "WrapText: " + value; } }
    public string Status { get => _status; set { _status = value; Changed(nameof(Status)); } }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed(string name) => PropertyChanged?.Invoke(this, new(name));
    public RenderSampleMenuModel()
    {
        _command = new MenuCommand(() => _enabled, () => Status = "New 命令执行成功。");
        var tools = new RenderSampleMenuNode("_Tools");
        tools.Children.Add(new("_New", _command));
        var export = new RenderSampleMenuNode("_Export");
        export.Children.Add(new("_Text", new MenuCommand(() => true, () => Status = "数据模板菜单 Export/Text 执行成功。")));
        tools.Children.Add(export); Nodes.Add(tools);
        Nodes.Add(new("_Action", new MenuCommand(() => true, () => Status = "数据模板菜单 Action 执行成功。")));
    }
    internal void ChangeDataMenu()
    {
        var tools = Nodes.First(node => node.Children.Count > 0);
        tools.Caption = "_Tools " + ++_revision;
        if ((_revision & 1) != 0) tools.Children.Add(new("Dynamic " + _revision, _command));
        else tools.Children.RemoveAt(tools.Children.Count - 1);
        Nodes.Move(0, Nodes.Count - 1);
        Status = "数据菜单已更新，原有节点及焦点状态保留。";
    }
    internal void ToggleCommand() { _enabled = !_enabled; _command.Refresh(); Status = "New CanExecute: " + _enabled; }
    private sealed class MenuCommand(Func<bool> canExecute, Action execute) : ICommand
    {
        public bool CanExecute(object? parameter) => canExecute();
        public void Execute(object? parameter) { if (CanExecute(parameter)) execute(); }
        public event EventHandler? CanExecuteChanged;
        internal void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
public sealed class RenderSampleMenuNode(string caption, ICommand? command = null) : INotifyPropertyChanged
{
    private string _caption = caption;
    public string Caption { get => _caption; set { if (_caption == value) return; _caption = value; PropertyChanged?.Invoke(this, new(nameof(Caption))); } }
    public ICommand? Command { get; } = command;
    public ObservableCollection<RenderSampleMenuNode> Children { get; } = new();
    public event PropertyChangedEventHandler? PropertyChanged;
}
