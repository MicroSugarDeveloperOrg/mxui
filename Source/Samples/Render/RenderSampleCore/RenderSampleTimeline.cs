using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Event history driven by ordinary observable models and commands.</summary>
public sealed class RenderSampleTimeline : DrawingStack
{
    public TimelineExampleModel Model { get; } = new();
    public DrawingTimeline History { get; }
    public RenderSampleTimeline()
    {
        Spacing = 22; DataContext = Model;
        void Label(string text) => Children.Add(new DrawingTextBlock { Text = text, Wrapping = TextLayoutWrapping.Wrap });
        Label("Timeline 时间轴：集合和条目通知驱动内容；加载动效遵循全局开关。操作通过 ViewModel 命令完成。");
        var actions = new DrawingWrapPanel { ItemSpacing = 12, LineSpacing = 12 };
        void Action(string title, ICommand command) => actions.Children.Add(new DrawingButton { Content = title, Command = command, Width = 130, Height = 32 });
        Action("追加事件", Model.Add); Action("切换加载", Model.ToggleLoading); Action("倒序显示", Model.Reverse); Action("修改事件", Model.Rename);
        Children.Add(actions);
        var basic = new DrawingWrapPanel { ItemSpacing = 50, LineSpacing = 24 };
        var left = new DrawingStack { Width = 420, Spacing = 12 };
        left.Children.Add(new DrawingTextBlock { Text = "基础 / 描边 / 普通 ViewModel" });
        History = BoundHistory(); left.Children.Add(History); basic.Children.Add(left);
        var right = new DrawingStack { Width = 420, Spacing = 12 };
        right.Children.Add(new DrawingTextBlock { Text = "实心 / 颜色 / 自定义节点" });
        right.Children.Add(new DrawingTimeline { Variant = TimelineVariant.Filled, ItemsSource = new[] {
            new DrawingTimelineInfo("创建订单", Color: TimelineColor.Success),
            new DrawingTimelineInfo("检查异常记录", Color: TimelineColor.Error),
            new DrawingTimelineInfo("上传资料，自定义图标", Icon: "↑"),
            new DrawingTimelineInfo("自定义紫色节点", IndicatorBrush: new SolidColorBrush(Color.FromRgb(114,46,209))),
            new DrawingTimelineInfo("正在同步后续记录", IsLoading: true),
            new DrawingTimelineInfo("等待处理", Color: TimelineColor.Disabled) } }); basic.Children.Add(right);
        Children.Add(basic);
        Label("交替排列 / 独立时间标签 / 长内容换行");
        Children.Add(new DrawingTimeline { Mode = TimelineMode.Alternate, ItemsSource = ExampleItems() });
        Label("末端排列 / 固定起始列宽");
        Children.Add(new DrawingTimeline { Mode = TimelineMode.End, TitleWidth = 530, ItemsSource = new[] {
            new DrawingTimelineInfo("等待仓库接单", "10:00"), new DrawingTimelineInfo("开始配送", "10:30", TimelineColor.Success) } });
        Label("横向 / 上下交替 / 时间标签");
        Children.Add(new DrawingTimeline { Orientation = Orientation.Horizontal, Mode = TimelineMode.Alternate, Variant = TimelineVariant.Filled, ItemsSource = ExampleItems() });
        Label("自定义数据模板：按钮命令和原始业务模型均保留");
        var custom = BoundHistory();
        custom.ItemTemplate = new DrawingDataTemplate(data =>
        {
            var item = (TimelineExampleItem)data!;
            var row = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 12 };
            var text = new DrawingTextBlock { Wrapping = TextLayoutWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            text.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<TimelineExampleItem, string>(item, static value => value.Content, nameof(TimelineExampleItem.Content)));
            row.Children.Add(text);
            row.Children.Add(new DrawingButton { Content = "查看", Command = item.Open, Height = 28, Width = 64 });
            return row;
        });
        Children.Add(custom);
    }
    private DrawingTimeline BoundHistory()
    {
        var control = new DrawingTimeline { ItemSelector = static data =>
        {
            var item = (TimelineExampleItem)data!;
            return new(item.Content, Color: item.Color, IsLoading: item.IsLoading);
        } };
        control.SetBinding(DrawingTimeline.ItemsSourceProperty, new TypedBinding<TimelineExampleModel, IEnumerable?>(Model, static value => value.Items, nameof(TimelineExampleModel.Items)));
        control.SetBinding(DrawingTimeline.IsReversedProperty, new TypedBinding<TimelineExampleModel, bool>(Model, static value => value.IsReversed, nameof(TimelineExampleModel.IsReversed)));
        return control;
    }
    private static DrawingTimelineInfo[] ExampleItems() => new[] {
        new DrawingTimelineInfo("创建服务请求", "2026-10-20 09:00", TimelineColor.Success),
        new DrawingTimelineInfo("核对资料：时间轴允许较长的业务说明，在内容区域自动换行，保持节点和轴线对齐。", "2026-10-20 09:30"),
        new DrawingTimelineInfo("等待处理结果", "2026-10-20 10:00", IsLoading: true) };
}

public sealed class TimelineExampleItem : INotifyPropertyChanged
{
    private string _content;
    private bool _loading;
    public TimelineExampleItem(string content, TimelineColor color = TimelineColor.Primary, bool loading = false)
    { _content = content; Color = color; _loading = loading; Open = new(() => Content = "已查看：" + Content); }
    public string Content { get => _content; set { if (_content == value) return; _content = value; PropertyChanged?.Invoke(this, new(nameof(Content))); } }
    public bool IsLoading { get => _loading; set { if (_loading == value) return; _loading = value; PropertyChanged?.Invoke(this, new(nameof(IsLoading))); } }
    public TimelineColor Color { get; }
    public Command Open { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed class TimelineExampleModel : INotifyPropertyChanged
{
    public ObservableCollection<TimelineExampleItem> Items { get; } = new() {
        new("创建服务请求", TimelineColor.Success), new("正在核对资料"), new("等待处理结果", loading: true) };
    private bool _reversed;
    public bool IsReversed { get => _reversed; set { if (_reversed == value) return; _reversed = value; PropertyChanged?.Invoke(this, new(nameof(IsReversed))); } }
    public Command Add { get; }
    public Command ToggleLoading { get; }
    public Command Reverse { get; }
    public Command Rename { get; }
    public TimelineExampleModel()
    {
        Add = new(() => Items.Add(new("新增事件 " + (Items.Count + 1))));
        ToggleLoading = new(() => Items[Items.Count - 1].IsLoading = !Items[Items.Count - 1].IsLoading, () => Items.Count > 0);
        Reverse = new(() => IsReversed = !IsReversed);
        Rename = new(() => Items[0].Content = Items[0].Content == "创建服务请求" ? "事件内容已通过模型更新" : "创建服务请求", () => Items.Count > 0);
        Items.CollectionChanged += (_, _) => { ToggleLoading.RaiseCanExecuteChanged(); Rename.RaiseCanExecuteChanged(); };
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
