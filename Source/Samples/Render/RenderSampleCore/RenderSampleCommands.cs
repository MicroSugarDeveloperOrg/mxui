using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using System.Windows.Input;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace MicroSugar.Mxui.RenderSample;

public partial class RenderSampleCommands
{
    public RenderSampleCommands()
    {
        InitializeModule();
        var model = new RenderSampleCommandModel(value => Status.Text = "Executed: " + value);
        DataContext = model;
        void RequestKeyboard(bool? visible)
        {
            if (MxuiApplication.SharedApplication?.Windows.Active is not { } window) { KeyboardStatus.Text = "无活动窗口"; return; }
            var keyboard = SoftKeyboard.For(window);
            var result = visible is bool show ? (show ? keyboard.Show() : keyboard.Hide()).ToString() : "读取状态";
            var environment = window.GetWindowEnvironment().Current;
            var pane = environment.InputPaneOcclusion;
            var regions = pane is null ? "未知" : environment.InputPaneOcclusionCount.ToString();
            KeyboardStatus.Text = $"能力：{keyboard.Capabilities}；请求：{result}；系统可见性：{keyboard.IsVisible?.ToString() ?? "未知"}；遮挡：{pane?.ToString() ?? "未知"}；实际遮挡区域数：{regions}";
        }
        ShowSoftKeyboard.Click += (_, _) => RequestKeyboard(true);
        HideSoftKeyboard.Click += (_, _) => RequestKeyboard(false);
        QuerySoftKeyboard.Click += (_, _) => RequestKeyboard(null);
        var nextCommand = 1;
        AddTool.Click += (_, _) => model.ToolCommands.Add(new("Action " + nextCommand++, model.RunCommand));
        RemoveTool.Click += (_, _) => { if (model.ToolCommands.Count > 2) model.ToolCommands.RemoveAt(model.ToolCommands.Count - 1); };
        MoveTool.Click += (_, _) => { if (model.ToolCommands.Count > 1) model.ToolCommands.Move(0, model.ToolCommands.Count - 1); };
        ResizeTool.Click += (_, _) => DataCommands.MaxWidth = DataCommands.MaxWidth < 400 ? 620 : 240;
        var menu = new DrawingStack { Spacing = 8 };
        var item = new DrawingButton { Content = "Secondary action", Height = 40, Width = 200 };
        menu.Children.Add(item);
        var flyout = new DrawingFlyout { Content = menu, Width = 220 };
        item.Click += (_, _) => { Status.Text = "Secondary action (primary command was not executed)"; flyout.Hide(); };
        Split.DropDownFlyout = flyout;
    }
}
public sealed class RenderSampleCommandModel : INotifyPropertyChanged
{
    public ICommand RunCommand { get; }
    public ICommand ToggleCommandPinned { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
    private readonly Action<string?> _run;
    private bool? _isCommandPinned = false;
    public bool? IsCommandPinned
    {
        get => _isCommandPinned;
        set
        {
            if (_isCommandPinned == value) return;
            _isCommandPinned = value;
            PropertyChanged?.Invoke(this, new(nameof(IsCommandPinned)));
            _run(value == true ? "pin file" : "unpin file");
        }
    }
    public ObservableCollection<RenderSampleToolCommand> ToolCommands { get; } = new();
    public RenderSampleCommandModel(Action<string?> run)
    {
        _run = run;
        RunCommand = new Command<string?>(run, static action => action != "publish");
        ToggleCommandPinned = new Command(() => IsCommandPinned = IsCommandPinned != true);
        ToolCommands.Add(new("固定", RunCommand, DrawingToolBarOverflowMode.Never));
        ToolCommands.Add(new("打开", RunCommand)); ToolCommands.Add(new("保存", RunCommand));
        ToolCommands.Add(new("撤销", RunCommand)); ToolCommands.Add(new("更多", RunCommand, DrawingToolBarOverflowMode.Always));
    }
}
public sealed class RenderSampleToolCommand(string caption, ICommand command, DrawingToolBarOverflowMode overflowMode = DrawingToolBarOverflowMode.Auto)
{
    public string Caption { get; } = caption;
    public ICommand Command { get; } = command;
    public DrawingToolBarOverflowMode OverflowMode { get; } = overflowMode;
}
