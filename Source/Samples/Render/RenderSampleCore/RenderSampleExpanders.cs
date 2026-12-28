using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleExpanders : DrawingStack
{
    public ExpanderSampleModel Model { get; } = new();
    public RenderSampleExpanders()
    {
        Spacing = 12;
        Children.Add(new DrawingTextBlock { Text = "Expander：标题点击、Space / Enter、Tab / Shift+Tab；正文操作保持独立。" });
        var body = new DrawingStack { Spacing = 8 };
        var editor = new DrawingTextBox { AutomationName = "展开区编辑", Height = 36 };
        editor.SetBinding(DrawingTextBox.TextProperty, new TypedBinding<ExpanderSampleModel, string>(Model,
            static m => m.Draft, nameof(ExpanderSampleModel.Draft), BindingMode.TwoWay, static (m, value) => m.Draft = value));
        body.Children.Add(editor);
        var bodyActions = new DrawingSpace { Orientation = Orientation.Horizontal, Spacing = 12, Wrap = true };
        bodyActions.Children.Add(new DrawingButton { Content = "正文独立操作", Width = 160, Command = Model.BodyAction });
        bodyActions.Children.Add(new DrawingButton { Content = "收起并返回标题", Width = 180, Command = Model.Collapse }); body.Children.Add(bodyActions);
        var primary = new DrawingExpander { Header = "绑定展开区", AutomationName = "绑定展开区", Content = body, ToggleCommand = Model.HeaderToggle };
        primary.SetBinding(DrawingExpander.IsExpandedProperty, new TypedBinding<ExpanderSampleModel, bool>(Model,
            static m => m.Expanded, nameof(ExpanderSampleModel.Expanded), BindingMode.TwoWay, static (m, value) => m.Expanded = value));
        primary.SetBinding(DrawingControl.IsEnabledProperty, new TypedBinding<ExpanderSampleModel, bool>(Model,
            static m => m.Enabled, nameof(ExpanderSampleModel.Enabled))); Children.Add(primary);
        Children.Add(new DrawingExpander { Header = "禁用展开区", AutomationName = "禁用展开区", Content = "保持折叠。", IsEnabled = false });
        Children.Add(new DrawingExpander { Header = "仅图标触发（保留 Drawing）", AutomationName = "仅图标触发", Content = "仅图标触发仍沿 Drawing 输入。", Trigger = DisclosureTrigger.Icon });
        Children.Add(new DrawingExpander { AutomationName = "交互标题回退", Header = new DrawingButton {
            Content = "标题内独立操作", Width = 180, Command = Model.HeaderAction }, Content = "标题内操作不会同时切换父展开区。" });
        var commands = new DrawingSpace { Orientation = Orientation.Horizontal, Spacing = 12, Wrap = true };
        commands.Children.Add(new DrawingButton { Content = "VM 切换展开", Width = 160, Command = Model.ToggleExpanded });
        commands.Children.Add(new DrawingButton { Content = "切换 Enabled", Width = 160, Command = Model.ToggleEnabled });
        commands.Children.Add(new DrawingButton { Content = "切换 CanExecute", Width = 170, Command = Model.ToggleAllowed }); Children.Add(commands);
        var status = new DrawingTextBlock(); status.SetBinding(DrawingTextBlock.TextProperty,
            new TypedBinding<ExpanderSampleModel, string>(Model, static m => m.Status, nameof(ExpanderSampleModel.Status))); Children.Add(status);

        var split = new DrawingSplitView { Height = 128, OpenPaneLength = 240, UseLightDismissOverlayMode = true,
            Pane = new DrawingButton { Content = "侧栏操作", Command = Model.ClosePane, Height = 36, VerticalAlignment = VerticalAlignment.Top },
            Content = new DrawingButton { Content = "打开侧栏", Command = Model.TogglePane, Height = 36, VerticalAlignment = VerticalAlignment.Top } };
        split.SetBinding(DrawingSplitView.IsPaneOpenProperty, new TypedBinding<ExpanderSampleModel, bool>(Model,
            static m => m.PaneOpen, nameof(ExpanderSampleModel.PaneOpen), BindingMode.TwoWay, static (m, value) => m.PaneOpen = value));
        Children.Add(split);

        var adjustable = new DrawingGrid { Height = 80 };
        adjustable.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1)) { MinWidth = 60 });
        adjustable.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Pixels(12)));
        adjustable.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1)) { MinWidth = 60 });
        var left = new DrawingButton { Content = "左侧区域" };
        var divider = new DrawingGridSplitter { AutomationName = "调整左右区域", ResizeDirection = GridResizeDirection.Columns,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext, KeyboardIncrement = 20 };
        var right = new DrawingButton { Content = "右侧区域" };
        DrawingGrid.SetColumn(divider, 1); DrawingGrid.SetColumn(right, 2);
        adjustable.Children.Add(left); adjustable.Children.Add(divider); adjustable.Children.Add(right);
        Children.Add(adjustable);
    }
}
public sealed class ExpanderSampleModel : INotifyPropertyChanged
{
    private bool _expanded = true, _enabled = true, _allowed = true;
    private string _draft = "编辑内容在折叠后保留";
    private bool _paneOpen;
    public bool PaneOpen { get => _paneOpen; set { if (_paneOpen == value) return; _paneOpen = value; Changed(nameof(PaneOpen)); } }
    public Command TogglePane { get; }
    public Command ClosePane { get; }
    private int _toggles, _bodyCalls, _headerCalls;
    public bool Expanded { get => _expanded; set { if (_expanded == value) return; _expanded = value; Changed(nameof(Expanded)); } }
    public bool Enabled => _enabled;
    public string Draft { get => _draft; set { if (_draft == value) return; _draft = value; Changed(nameof(Draft)); } }
    public string Status => $"VM.Expanded={Expanded} · Enabled={Enabled} · CanExecute={_allowed} · Toggles={_toggles} · Body={_bodyCalls} · Header={_headerCalls}\nDraft={Draft}";
    public Command HeaderToggle { get; }
    public Command BodyAction { get; }
    public Command HeaderAction { get; }
    public Command Collapse { get; }
    public Command ToggleExpanded { get; }
    public Command ToggleEnabled { get; }
    public Command ToggleAllowed { get; }
    public ExpanderSampleModel()
    {
        TogglePane = new(() => PaneOpen = !PaneOpen); ClosePane = new(() => PaneOpen = false);
        HeaderToggle = new(() => { _toggles++; Changed(nameof(Status)); }, () => _allowed);
        BodyAction = new(() => { _bodyCalls++; Changed(nameof(Status)); });
        HeaderAction = new(() => { _headerCalls++; Changed(nameof(Status)); });
        Collapse = new(() => Expanded = false); ToggleExpanded = new(() => Expanded = !Expanded);
        ToggleEnabled = new(() => { _enabled = !_enabled; Changed(nameof(Enabled)); });
        ToggleAllowed = new(() => { _allowed = !_allowed; HeaderToggle.RaiseCanExecuteChanged(); Changed(nameof(Status)); });
    }
    private void Changed(string name) { PropertyChanged?.Invoke(this, new(name)); if (name != nameof(Status)) PropertyChanged?.Invoke(this, new(nameof(Status))); }
    public event PropertyChangedEventHandler? PropertyChanged;
}
