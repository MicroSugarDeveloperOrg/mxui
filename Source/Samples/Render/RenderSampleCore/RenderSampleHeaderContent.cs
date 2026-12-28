using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleHeaderContent : DrawingStack
{
    public HeaderContentExampleModel Model { get; } = new();
    public DrawingHeaderContentControl Card { get; }
    public DrawingHeaderContentControl HoverCard { get; }
    public DrawingHeaderContentControl LoadingCard { get; }
    public RenderSampleHeaderContent()
    {
        Spacing = 24; ClipToBounds = false; DataContext = Model;
        Children.Add(new DrawingTextBlock { Text = "HeaderContentControl：通用标题/内容容器，默认样式参考 Ant Design Card。各区域可绑定普通 ViewModel 或提供模板。", Wrapping = TextLayoutWrapping.Wrap });
        var commands = new DrawingSpace { Wrap = true };
        void Action(string title, Command command) => commands.Children.Add(new DrawingButton { Content = title, Command = command, Width = 130, Height = 32 });
        Action("修改标题/正文", Model.Rename); Action("切换加载状态", Model.ToggleLoading); Action("切换卡片尺寸", Model.CycleSize); Action("允许/禁止操作", Model.ToggleAllowed);
        Children.Add(commands);
        var first = Row(); Card = new DrawingHeaderContentControl { Width = 460, HeaderExtra = Model, HeaderExtraTemplate = new DrawingDataTemplate(data => new DrawingButton { Content = "更多", Command = ((HeaderContentExampleModel)data!).Open, Width = 64, Height = 28 }), Content = Model,
            ContentTemplate = BodyTemplate(), Footer = Model.Actions, FooterTemplate = ActionsTemplate() };
        Card.SetBinding(DrawingHeaderContentControl.HeaderProperty, new TypedBinding<HeaderContentExampleModel, object?>(Model, static model => model.Title, nameof(HeaderContentExampleModel.Title)));
        Card.SetBinding(CardAssist.SizeProperty, new TypedBinding<HeaderContentExampleModel, CardSize>(Model, static model => model.Size, nameof(HeaderContentExampleModel.Size)));
        first.Children.Add(Card);
        var cover = new DrawingBorder { Height = 134, Background = new SolidColorBrush(Color.FromRgb(230,244,255)), Child = new DrawingTextBlock { Text = "Mxui · 自绘封面", FontSize = 26, Foreground = new SolidColorBrush(Color.FromRgb(22,119,255)), TextAlignment = TextLayoutAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        first.Children.Add(new DrawingHeaderContentControl { Width = 460, Cover = cover, Content = new DrawingStack { Spacing = 8, Children = {
            new DrawingTextBlock { Text = "自定义封面与内容", FontSize = 16, FontWeight = MicroSugar.Mxui.Typography.FontWeight.Bold },
            new DrawingTextBlock { Text = "封面、内容与页脚均采用通用插槽。" } } }, Footer = Model.Actions, FooterTemplate = ActionsTemplate() });
        Children.Add(first);
        var variants = Row();
        var small = new DrawingHeaderContentControl { Width = 300, Header = "Small / 紧凑尺寸", Content = "正文内边距 12\n标题区域最小高度 38" }; CardAssist.SetSize(small, CardSize.Small); variants.Children.Add(small);
        var borderless = new DrawingHeaderContentControl { Width = 300, Header = "Borderless / 无边框", Content = "容器没有外边框\n保留标题分隔线和阴影" }; CardAssist.SetVariant(borderless, CardVariant.Borderless); variants.Children.Add(borderless);
        HoverCard = new DrawingHeaderContentControl { Width = 300, Header = "Hoverable / 悬浮效果", Content = "移入整张卡片观察阴影变化\n动效遵循全局开关" }; CardAssist.SetIsHoverable(HoverCard, true); variants.Children.Add(HoverCard);
        Children.Add(variants);
        var last = Row();
        LoadingCard = new DrawingHeaderContentControl { Width = 460, Header = "Loading / 加载状态", Content = "数据加载完成后显示原始内容。\n切换加载不会替换业务模型。" };
        LoadingCard.SetBinding(CardAssist.IsLoadingProperty, new TypedBinding<HeaderContentExampleModel, bool>(Model, static model => model.IsLoading, nameof(HeaderContentExampleModel.IsLoading))); last.Children.Add(LoadingCard);
        var inner = new DrawingHeaderContentControl { Header = "Inner / 内嵌标题", Content = "这是嵌套容器的内容。" }; CardAssist.SetIsInner(inner, true);
        last.Children.Add(new DrawingHeaderContentControl { Width = 460, Header = "嵌套卡片", Content = inner }); Children.Add(last);
        Children.Add(new DrawingHeaderContentControl { Header = Model, HeaderExtra = Model, HeaderExtraTemplate = new DrawingDataTemplate(data => new DrawingButton { Content = "操作", Command = ((HeaderContentExampleModel)data!).Open, Width = 64, Height = 28 }),
            HeaderTemplate = new DrawingDataTemplate(data =>
            {
                var model = (HeaderContentExampleModel)data!; var text = new DrawingTextBlock { Trimming = TextLayoutTrimming.CharacterEllipsis };
                text.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<HeaderContentExampleModel, string>(model, static value => "● " + value.Title, nameof(HeaderContentExampleModel.Title))); return text;
            }), Content = "标题区域可提供自己的模板；嵌入 Tabs、Space 或其他控件时继续遵循它们的绑定与命令机制。" });
        var status = new DrawingTextBlock(); status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<HeaderContentExampleModel, string>(Model, static model => model.Status, nameof(HeaderContentExampleModel.Status))); Children.Add(status);
    }
    private static DrawingSpace Row() => new() { Wrap = true, ColumnSpacing = 24, RowSpacing = 24, Alignment = SpaceAlignment.Start, ClipToBounds = false };
    private static DrawingDataTemplate BodyTemplate() => new(data =>
    {
        var model = (HeaderContentExampleModel)data!; var stack = new DrawingStack { Spacing = 8 };
        var text = new DrawingTextBlock { Wrapping = TextLayoutWrapping.Wrap };
        text.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<HeaderContentExampleModel, string>(model, static value => value.Description, nameof(HeaderContentExampleModel.Description))); stack.Children.Add(text);
        stack.Children.Add(new DrawingTextBlock { Text = "HeaderExtra、正文和页脚中的按钮遵循 CanExecute。", Wrapping = TextLayoutWrapping.Wrap }); return stack;
    });
    private static DrawingDataTemplate ActionsTemplate() => new(data => new DrawingSpace { ItemsSource = (ObservableCollection<HeaderContentAction>)data!, HorizontalAlignment = HorizontalAlignment.Center,
        ColumnSpacing = 20, ItemTemplate = new DrawingDataTemplate(item => new DrawingButton { Content = ((HeaderContentAction)item!).Title, Command = ((HeaderContentAction)item!).Command, Width = 82, Height = 28, Margin = new Thickness(6) }) });
}

public sealed record HeaderContentAction(string Title, Command Command);
public sealed class HeaderContentExampleModel : INotifyPropertyChanged
{
    private string _title = "通用 HeaderContentControl";
    private string _description = "普通 ViewModel 通过 Header、Content 和各区域模板驱动界面。";
    private string _status = "点击卡片内的操作按钮，命令状态会反馈到这里。";
    private bool _loading = true, _allowed = true;
    private CardSize _size;
    public string Title { get => _title; set { if (_title == value) return; _title = value; Notify(nameof(Title)); } }
    public string Description { get => _description; set { if (_description == value) return; _description = value; Notify(nameof(Description)); } }
    public string Status { get => _status; private set { _status = value; Notify(nameof(Status)); } }
    public bool IsLoading { get => _loading; set { if (_loading == value) return; _loading = value; Notify(nameof(IsLoading)); } }
    public CardSize Size { get => _size; set { if (_size == value) return; _size = value; Notify(nameof(Size)); } }
    public ObservableCollection<HeaderContentAction> Actions { get; } = new();
    public Command Rename { get; }
    public Command ToggleLoading { get; }
    public Command CycleSize { get; }
    public Command ToggleAllowed { get; }
    public Command Open { get; }
    public HeaderContentExampleModel()
    {
        Open = new(() => Status = "命令已执行：" + Title, () => _allowed);
        Rename = new(() => { Title = Title == "通用 HeaderContentControl" ? "标题已通过 ViewModel 更新" : "通用 HeaderContentControl"; Description = Description.StartsWith("普通", StringComparison.Ordinal) ? "正文属性通知已更新；模板无需重新创建。" : "普通 ViewModel 通过 Header、Content 和各区域模板驱动界面。"; });
        ToggleLoading = new(() => IsLoading = !IsLoading);
        CycleSize = new(() => Size = Size == CardSize.Medium ? CardSize.Small : CardSize.Medium);
        ToggleAllowed = new(() => { _allowed = !_allowed; Open.RaiseCanExecuteChanged(); Status = _allowed ? "已允许操作" : "操作被 CanExecute 禁止"; });
        Actions.Add(new("查看", Open)); Actions.Add(new("编辑", Open)); Actions.Add(new("更多", Open));
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify(string name) => PropertyChanged?.Invoke(this, new(name));
}
