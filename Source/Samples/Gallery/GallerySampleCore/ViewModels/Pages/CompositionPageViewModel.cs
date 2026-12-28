using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

/// <summary>Ordinary MVVM state; the view reads diagnostics only on an explicit user command.</summary>
public sealed class CompositionPageViewModel : PageViewModelBase
{
    private DrawingAnimationMode _mode;
    private DrawingAnimationRasterization _rasterization;
    private double _springWidth = 140;
    private string _animationClasses = "composition-target";
    private string _status = "默认 Shared。选择动画并播放，随后读取实际状态；Auto 不保证一定独立执行。";
    private int _clickCount;
    private string _editorText = "动画期间仍可编辑、选中并复制";
    private string _contentClasses = "composition-primary";
    private string _springClasses = "composition-spring";
    public string SpringClasses { get => _springClasses; private set => SetProperty(ref _springClasses, value); }
    public IReadOnlyList<string> ScrollItems { get; } = Enumerable.Range(1, 400).Select(index => $"虚拟项 {index} · 准备窗口交接").ToArray();
    public RelayCommand RetargetNativeSpring { get; }
    public RelayCommand PlayEditor { get; }
    public string ContentClasses { get => _contentClasses; private set => SetProperty(ref _contentClasses, value); }
    public RelayCommand RefreshContent { get; }
    public DrawingAnimationMode Mode
    {
        get => _mode;
        set { if (SetProperty(ref _mode, value)) OnPropertyChanged(nameof(ModeLabel)); }
    }
    public string ModeLabel => "当前策略：" + Mode;
    public DrawingAnimationRasterization Rasterization
    {
        get => _rasterization;
        set { if (SetProperty(ref _rasterization, value)) OnPropertyChanged(nameof(RasterizationLabel)); }
    }
    public string RasterizationLabel => Rasterization.ToString();
    public double SpringWidth { get => _springWidth; private set => SetProperty(ref _springWidth, value); }
    public RelayCommand SelectRasterization { get; }
    public RelayCommand RetargetSpring { get; }
    public RelayCommand SelectMode { get; }
    public string AnimationClasses { get => _animationClasses; private set => SetProperty(ref _animationClasses, value); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public int ClickCount { get => _clickCount; private set => SetProperty(ref _clickCount, value); }
    public string EditorText { get => _editorText; set => SetProperty(ref _editorText, value); }
    public RelayCommand CountClick { get; }
    public RelayCommand Play { get; }
    public RelayCommand Stop { get; }
    public RelayCommand Inspect { get; }
    internal Func<string>? ReadDiagnostics { get; set; }

    public CompositionPageViewModel() : base("Composition 合成动画", "同一套时间线、主题和控件树；观察共享与独立执行的真实差异")
    {
        SelectRasterization = new(value => Rasterization = value as string == "CachedPixels" ? DrawingAnimationRasterization.CachedPixels : DrawingAnimationRasterization.Exact);
        RetargetSpring = new(() => SpringWidth = SpringWidth == 140 ? 260 : 140);
        RetargetNativeSpring = new(() => SpringClasses = SpringClasses == "composition-spring" ? "composition-spring-dim" : "composition-spring");
        PlayEditor = new(() => AnimationClasses = "editor-only motion-translate");
        RefreshContent = new(() => ContentClasses = ContentClasses == "composition-primary" ? "composition-secondary" : "composition-primary");
        SelectMode = new(value => Mode = (value as string) switch
        {
            "Auto" => DrawingAnimationMode.Auto,
            "IndependentRequired" => DrawingAnimationMode.IndependentRequired,
            _ => DrawingAnimationMode.Shared
        });
        Play = new(value =>
        {
            var kind = value as string ?? "fade";
            AnimationClasses = "composition-target motion-" + kind;
            Status = "已激活 " + kind + "；可读取实际路径。重复同一种动画前先停止，不通过换类名强制重启动画。";
        });
        Stop = new(() => { AnimationClasses = "composition-target"; Status = "已撤销动画选择器；显示底层样式，资源随框架生命周期释放。"; });
        Inspect = new(() => Status = ReadDiagnostics?.Invoke() ?? "页面尚未挂载。" );
        CountClick = new(() => ClickCount++);
    }
}
