using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>All workflow actions and state live in an ordinary observable ViewModel.</summary>
public sealed class RenderSampleSteps : DrawingStack
{
    public StepsExampleModel Model { get; } = new();
    public DrawingSteps Workflow { get; }
    public RenderSampleSteps()
    {
        DataContext = Model; Spacing = 22; ClipToBounds = false;
        void Label(string text) => Children.Add(new DrawingTextBlock { Text = text, Wrapping = TextLayoutWrapping.Wrap });
        Label("Steps 步骤条：通过 ViewModel 的集合、当前步骤和命令驱动流程。");
        Workflow = BoundWorkflow(); Workflow.AutomationName = "业务工作流"; Children.Add(Workflow);
        var status = new DrawingTextBlock();
        status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<StepsExampleModel, string>(Model, static model => model.LastAction, nameof(StepsExampleModel.LastAction)));
        Children.Add(status);
        var actions = new DrawingWrapPanel { ItemSpacing = 12, LineSpacing = 12 };
        void Action(string title, ICommand command) => actions.Children.Add(new DrawingButton { Content = title, Command = command, Height = 32, Width = 130 });
        Action("上一步", Model.Back); Action("下一步 / 完成", Model.Next); Action("切换错误状态", Model.ToggleError); Action("开放最后一步", Model.AllowLast); Action("修改步骤标题", Model.Rename);
        Children.Add(actions);
        Label("小尺寸 / 描边 / 当前步骤进度");
        Children.Add(new DrawingSteps { ItemsSource = ExampleItems(), CurrentIndex = 1, Size = StepsSize.Small, Variant = StepsVariant.Outlined, Percent = 65, IsResponsive = false });
        Label("圆点样式与下方标题");
        Children.Add(new DrawingSteps { ItemsSource = ExampleItems(), CurrentIndex = 1, Type = StepsType.Dot, IsResponsive = false });
        Label("导航样式：与上方流程绑定同一个当前步骤");
        var navigation = BoundWorkflow(); navigation.Type = StepsType.Navigation; navigation.Size = StepsSize.Small; Children.Add(navigation);
        var vertical = new DrawingWrapPanel { ItemSpacing = 80, LineSpacing = 24, ClipToBounds = false };
        vertical.Children.Add(new DrawingSteps { Width = 380, ItemsSource = ExampleItems(), CurrentIndex = 1, Orientation = Orientation.Vertical, Status = StepStatus.Error });
        vertical.Children.Add(new DrawingSteps { Width = 380, ItemsSource = new[] {
            new DrawingStep { Title = "身份验证", Description = "自定义图标", Icon = "◎" },
            new DrawingStep { Title = "提交资料", Description = "普通内容数据作为图标", Icon = "↑" },
            new DrawingStep { Title = "审核完成", Description = "等待完成", Icon = "☆" } }, CurrentIndex = 1, Orientation = Orientation.Vertical });
        Children.Add(vertical);
        Label("自定义数据模板：仍然使用原始 ViewModel 作为 DataContext");
        var custom = BoundWorkflow(); custom.TitlePlacement = StepsTitlePlacement.Vertical;
        custom.ItemTemplate = new DrawingDataTemplate(data =>
        {
            var item = (StepsExampleItem)data!;
            var text = new DrawingTextBlock { Wrapping = TextLayoutWrapping.Wrap };
            text.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<StepsExampleItem, string>(item, static value => "• " + value.Title, nameof(StepsExampleItem.Title)));
            return text;
        });
        Children.Add(custom);
        var add = new DrawingButton { Content = "通过集合追加步骤", Command = Model.Add, Width = 200, Height = 32, HorizontalAlignment = HorizontalAlignment.Left }; Children.Add(add);
    }
    private DrawingSteps BoundWorkflow()
    {
        var control = new DrawingSteps { ItemSelector = static data =>
        {
            var item = (StepsExampleItem)data!;
            return new(item.Title, item.Description, item.SubTitle, Status: item.Status, IsEnabled: item.IsEnabled);
        }, IsNavigationEnabled = true };
        control.SetBinding(DrawingSteps.ItemsSourceProperty, new TypedBinding<StepsExampleModel, IEnumerable?>(Model, static model => model.Items, nameof(StepsExampleModel.Items)));
        control.SetBinding(DrawingSteps.CurrentIndexProperty, new TypedBinding<StepsExampleModel, int>(Model, static model => model.CurrentIndex,
            nameof(StepsExampleModel.CurrentIndex), BindingMode.TwoWay, static (model, value) => model.CurrentIndex = value));
        control.SetBinding(DrawingSteps.StatusProperty, new TypedBinding<StepsExampleModel, StepStatus>(Model, static model => model.Status, nameof(StepsExampleModel.Status)));
        control.SetBinding(DrawingSteps.PercentProperty, new TypedBinding<StepsExampleModel, double?>(Model, static model => model.Percent, nameof(StepsExampleModel.Percent)));
        control.SetBinding(DrawingSteps.NavigateCommandProperty, new TypedBinding<StepsExampleModel, ICommand?>(Model, static model => model.Navigate, nameof(StepsExampleModel.Navigate)));
        return control;
    }
    private static DrawingStep[] ExampleItems() => new[] {
        new DrawingStep { Title = "已完成", Description = "填写基本信息" },
        new DrawingStep { Title = "进行中", Description = "核对并提交资料", SubTitle = "预计 2 分钟" },
        new DrawingStep { Title = "待处理", Description = "等待流程结束" } };
}

public sealed class StepsExampleItem : INotifyPropertyChanged
{
    private string _title;
    private bool _enabled = true;
    private StepStatus? _status;
    public StepsExampleItem(string title, string description) { _title = title; Description = description; }
    public string Title { get => _title; set { if (_title == value) return; _title = value; PropertyChanged?.Invoke(this, new(nameof(Title))); } }
    public string Description { get; }
    public string? SubTitle { get; init; }
    public bool IsEnabled { get => _enabled; set { if (_enabled == value) return; _enabled = value; PropertyChanged?.Invoke(this, new(nameof(IsEnabled))); } }
    public StepStatus? Status { get => _status; set { if (_status == value) return; _status = value; PropertyChanged?.Invoke(this, new(nameof(Status))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class StepsExampleModel : INotifyPropertyChanged
{
    public ObservableCollection<StepsExampleItem> Items { get; } = new() {
        new("填写信息", "输入账户资料"), new("核对资料", "检查所有必填项"), new("提交审核", "确认申请内容"), new("完成", "最后一步受命令校验控制") };
    private int _current = 1;
    private bool _error, _allowLast;
    private string _last = "当前步骤由 ViewModel 双向绑定；点击步骤或使用命令按钮切换。";
    public int CurrentIndex
    {
        get => _current;
        set
        {
            if (_current == value) return; _current = value; _error = false;
            Notify(nameof(CurrentIndex)); Notify(nameof(Status)); Notify(nameof(Percent));
            Next.RaiseCanExecuteChanged(); Back.RaiseCanExecuteChanged();
        }
    }
    public StepStatus Status => _error ? StepStatus.Error : StepStatus.Process;
    public double? Percent => _error ? null : 35;
    public string LastAction { get => _last; private set { _last = value; Notify(nameof(LastAction)); } }
    public Command<DrawingStepNavigationRequest> Navigate { get; }
    public Command Next { get; }
    public Command Back { get; }
    public Command ToggleError { get; }
    public Command AllowLast { get; }
    public Command Rename { get; }
    public Command Add { get; }
    public StepsExampleModel()
    {
        Navigate = new(request => LastAction = $"命令收到：{request.PreviousIndex + 1} → {request.Index + 1}", request => request.Index < 3 || _allowLast);
        Next = new(() => CurrentIndex++, () => CurrentIndex < Items.Count);
        Back = new(() => CurrentIndex--, () => CurrentIndex > 0);
        ToggleError = new(() => { _error = !_error; Notify(nameof(Status)); Notify(nameof(Percent)); });
        AllowLast = new(() => { _allowLast = !_allowLast; Navigate.RaiseCanExecuteChanged(); LastAction = _allowLast ? "已开放最后一步" : "最后一步重新受限"; });
        Rename = new(() => { Items[0].Title = Items[0].Title == "填写信息" ? "账户信息已更新" : "填写信息"; });
        Add = new(() => { Items.Add(new("新增步骤 " + (Items.Count + 1), "ObservableCollection 通知更新")); Next.RaiseCanExecuteChanged(); });
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify(string name) => PropertyChanged?.Invoke(this, new(name));
}
