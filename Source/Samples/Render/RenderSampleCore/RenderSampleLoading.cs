using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleSkeletons : DrawingStack
{
    public LoadingExampleModel Model { get; } = new(true);
    public DrawingSkeleton Main { get; }
    public RenderSampleSkeletons()
    {
        Spacing = 20; Label("Skeleton 骨架屏", 24);
        Label("首次等待内容时显示结构占位；完成后呈现原内容，输入和绑定保留。Active 开启扫光，全局关闭动效后保留静态占位。");
        var actions = new DrawingSpace { Spacing = 12, Wrap = true };
        actions.Children.Add(new DrawingButton { Content = "加载 / 呈现内容", Command = Model.ToggleLoading });
        actions.Children.Add(new DrawingButton { Content = "Active 开 / 关", Command = Model.ToggleActive }); Children.Add(actions);
        var body = new DrawingStack { Spacing = 12 };
        body.Children.Add(new DrawingTextBlock { Text = "内容已经准备好", FontSize = 18 });
        body.Children.Add(new DrawingTextBox { Text = "切换加载状态后，此处输入仍保留" });
        Main = new DrawingSkeleton { Content = body }; BindLoading(Main); SkeletonAssist.SetShowAvatar(Main, true); Children.Add(Main);
        Label("基础：标题与段落 / 圆角与自定义行宽");
        var basic = Placeholder(); Children.Add(basic);
        var round = Placeholder(); SkeletonAssist.SetIsRound(round, true); SkeletonAssist.SetRows(round, 4);
        SkeletonAssist.SetRowWidths(round, new[] { 1d, .85, .95, .55 }); SkeletonAssist.SetTitleWidth(round, .6); Children.Add(round);
        Label("Avatar / Button / Input：三种尺寸与 Circle、Square、Round");
        foreach (var size in new[] { SkeletonSize.Small, SkeletonSize.Medium, SkeletonSize.Large })
        {
            var row = new DrawingSpace { Spacing = 16, Wrap = true, Alignment = SpaceAlignment.Center };
            foreach (var kind in new[] { SkeletonKind.Avatar, SkeletonKind.Button, SkeletonKind.Input })
            { var element = Placeholder(kind); SkeletonAssist.SetSize(element, size); row.Children.Add(element); }
            Children.Add(row);
        }
        var shapes = new DrawingSpace { Spacing = 16, Wrap = true };
        foreach (var shape in new[] { SkeletonShape.Default, SkeletonShape.Circle, SkeletonShape.Square, SkeletonShape.Round })
        { var element = Placeholder(SkeletonKind.Button); SkeletonAssist.SetShape(element, shape); shapes.Children.Add(element); } Children.Add(shapes);
        Label("Image / Node / Block 按钮");
        var media = new DrawingSpace { Spacing = 16, Wrap = true };
        media.Children.Add(Placeholder(SkeletonKind.Image)); var node = Placeholder(SkeletonKind.Node); node.Width = 160; node.Height = 96; media.Children.Add(node); Children.Add(media);
        var block = Placeholder(SkeletonKind.Button); SkeletonAssist.SetIsBlock(block, true); Children.Add(block);
        Label("列表式占位 / RTL");
        for (var i = 0; i < 2; i++)
        { var row = Placeholder(); SkeletonAssist.SetShowAvatar(row, true); SkeletonAssist.SetRows(row, 2); if (i == 1) row.FlowDirection = DrawingFlowDirection.RightToLeft; Children.Add(row); }
    }
    private DrawingSkeleton Placeholder(SkeletonKind kind = SkeletonKind.Article)
    { var skeleton = new DrawingSkeleton(); SkeletonAssist.SetKind(skeleton, kind); BindActive(skeleton); return skeleton; }
    private void BindLoading(DrawingSkeleton skeleton)
    { skeleton.SetBinding(DrawingSkeleton.IsLoadingProperty, new TypedBinding<LoadingExampleModel, bool>(Model, static m => m.Loading, nameof(LoadingExampleModel.Loading))); BindActive(skeleton); }
    private void BindActive(DrawingSkeleton skeleton) => skeleton.SetBinding(SkeletonAssist.IsActiveProperty,
        new TypedBinding<LoadingExampleModel, bool>(Model, static m => m.Active, nameof(LoadingExampleModel.Active)));
    private void Label(string text, double size = 14) => Children.Add(new DrawingTextBlock { Text = text, FontSize = size, Wrapping = TextLayoutWrapping.Wrap });
}

public sealed class RenderSampleSpins : DrawingStack
{
    public LoadingExampleModel Model { get; } = new(false);
    public DrawingSpin Main { get; }
    public DrawingSpin Fullscreen { get; }
    public RenderSampleSpins()
    {
        Spacing = 24; Label("Spin 加载动画", 24);
        Label("独立加载、内容遮罩、延迟防闪烁、自定义指示器、真实进度和场景全屏；动效关闭时仍保留加载提示。");
        var sizes = new DrawingSpace { Spacing = 40, Wrap = true, Alignment = SpaceAlignment.Center };
        foreach (var size in new[] { SpinSize.Small, SpinSize.Medium, SpinSize.Large })
        { var spin = new DrawingSpin { Description = size.ToString() }; SpinAssist.SetSize(spin, size); sizes.Children.Add(spin); } Children.Add(sizes);
        Label("嵌入内容 / MVVM：显示加载时阻止内容输入，停止后恢复");
        var actions = new DrawingSpace { Spacing = 12, Wrap = true };
        actions.Children.Add(new DrawingButton { Content = "开始 / 完成加载", Command = Model.ToggleLoading });
        actions.Children.Add(new DrawingButton { Content = "短请求 100ms", Command = Model.ShortRequest });
        actions.Children.Add(new DrawingButton { Content = "长请求 2s", Command = Model.LongRequest }); Children.Add(actions);
        var body = new DrawingStack { Spacing = 12 };
        body.Children.Add(new DrawingTextBlock { Text = "内容区域", FontSize = 18 });
        body.Children.Add(new DrawingTextBlock { Text = "Delay=300ms，短请求不会闪现加载指示；真正等待时内容变淡并暂停交互。", Wrapping = TextLayoutWrapping.Wrap });
        body.Children.Add(new DrawingTextBox { Text = "等待前后的输入值保持" });
        Main = new DrawingSpin { HorizontalAlignment = HorizontalAlignment.Stretch, Delay = TimeSpan.FromMilliseconds(300), Description = "正在加载…", Content = new DrawingBorder { Padding = new Thickness(20), Child = body } };
        Main.SetBinding(DrawingSpin.IsSpinningProperty, new TypedBinding<LoadingExampleModel, bool>(Model, static m => m.Loading, nameof(LoadingExampleModel.Loading))); Children.Add(Main);
        Label("自定义指示器与描述模板");
        var custom = new DrawingSpin { Indicator = "请求", IndicatorTemplate = new DrawingDataTemplate(_ => new AntDesignButtonLoading { Width = 28, Height = 28, Foreground = new MicroSugar.Mxui.Media.SolidColorBrush(MicroSugar.Mxui.Media.Color.FromHtml("#1677ff")) }),
            Description = "可替换 IndicatorTemplate / DescriptionTemplate", DescriptionTemplate = new DrawingDataTemplate(value => new DrawingTextBlock { Text = value as string ?? "", FontWeight = MicroSugar.Mxui.Typography.FontWeight.Bold }) }; Children.Add(custom);
        Label("进度模式：0–100 显示实际进度；IsIndeterminate=true 显示动态圆环，遵循全局动效设置");
        var progressRow = new DrawingSpace { Spacing = 24, Wrap = true, Alignment = SpaceAlignment.Center };
        foreach (var percent in new double?[] { 0, 35, 75, 100, null })
        { var spin = new DrawingSpin { Percent = percent, IsIndeterminate = percent is null, Description = percent is null ? "Auto 圆环" : $"{percent:0}%" }; SpinAssist.SetSize(spin, SpinSize.Large); progressRow.Children.Add(spin); } Children.Add(progressRow);
        Label("全屏加载：覆盖当前 DrawingScene，2 秒后由业务模型完成");
        Fullscreen = new DrawingSpin { IsFullscreen = true, Description = "正在加载，请稍候…" }; SpinAssist.SetSize(Fullscreen, SpinSize.Large);
        Fullscreen.SetBinding(DrawingSpin.IsSpinningProperty, new TypedBinding<LoadingExampleModel, bool>(Model, static m => m.FullscreenLoading, nameof(LoadingExampleModel.FullscreenLoading)));
        Children.Add(new DrawingButton { Content = "显示全屏加载 2s", Command = Model.FullscreenRequest }); Children.Add(Fullscreen);
    }
    private void Label(string text, double size = 14) => Children.Add(new DrawingTextBlock { Text = text, FontSize = size, Wrapping = TextLayoutWrapping.Wrap });
}

public sealed class LoadingExampleModel(bool loading) : INotifyPropertyChanged
{
    private bool _loading = loading, _active = true, _fullscreenLoading;
    private int _request;
    public bool Loading { get => _loading; set { if (_loading == value) return; _loading = value; Changed(nameof(Loading)); } }
    public bool Active { get => _active; set { if (_active == value) return; _active = value; Changed(nameof(Active)); } }
    public bool FullscreenLoading { get => _fullscreenLoading; set { if (_fullscreenLoading == value) return; _fullscreenLoading = value; Changed(nameof(FullscreenLoading)); } }
    private Command? _toggle, _toggleActive, _short, _long, _fullscreen;
    public Command ToggleLoading => _toggle ??= new(() => { _request++; Loading = !Loading; });
    public Command ToggleActive => _toggleActive ??= new(() => Active = !Active);
    public Command ShortRequest => _short ??= new(() => _ = RequestAsync(100, false));
    public Command LongRequest => _long ??= new(() => _ = RequestAsync(2000, false));
    public Command FullscreenRequest => _fullscreen ??= new(() => _ = RequestAsync(2000, true));
    private async Task RequestAsync(int milliseconds, bool fullscreen)
    {
        var dispatcher = MxuiApplication.SharedApplication.Dispatcher;
        var request = fullscreen ? 0 : ++_request;
        if (fullscreen) FullscreenLoading = true; else Loading = true;
        await Task.Delay(milliseconds).ConfigureAwait(false);
        await dispatcher.InvokeAsync(() => { if (fullscreen) FullscreenLoading = false; else if (_request == request) Loading = false; }).ConfigureAwait(false);
    }
    private void Changed(string name) => PropertyChanged?.Invoke(this, new(name));
    public event PropertyChangedEventHandler? PropertyChanged;
}
